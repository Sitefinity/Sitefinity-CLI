using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Sitefinity_CLI.Exceptions;
using Sitefinity_CLI.Services.Contracts;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Sitefinity_CLI.Services
{
    internal class ResourcePackageProvider : IResourcePackageProvider
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ResourcePackageProvider> _logger;

        public ResourcePackageProvider(IHttpClientFactory httpClientFactory, IConfiguration configuration, ILogger<ResourcePackageProvider> logger)
        {
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
            _logger = logger;
            CacheRootPath = ResolveCacheRootPath(configuration);
        }

        public string CacheRootPath { get; }

        public async Task<string> GetResourcePackagesPathAsync(string sitefinityVersion, bool refresh = false)
        {
            var version = ParseSitefinityVersion(sitefinityVersion);

            if (!refresh)
            {
                var cachedTagPath = GetLatestCachedTagPath(version);
                if (cachedTagPath != null)
                {
                    return cachedTagPath;
                }
            }

            var tag = await ResolveTagAsync(version);
            var tagPath = Path.Combine(CacheRootPath, tag);

            await DownloadAsync(tag, tagPath);

            return tagPath;
        }

        public IEnumerable<string> GetPackageNames(string resourcePackagesPath)
        {
            if (!Directory.Exists(resourcePackagesPath))
            {
                return Enumerable.Empty<string>();
            }

            return Directory.GetDirectories(resourcePackagesPath)
                .Select(Path.GetFileName)
                .Where(name => !name.StartsWith('.'))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static string ResolveCacheRootPath(IConfiguration configuration)
        {
            var configuredPath = configuration?[Constants.ResourcePackagesCachePathConfigKey];
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                return configuredPath;
            }

            var environmentPath = Environment.GetEnvironmentVariable(Constants.ResourcePackagesCacheEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(environmentPath))
            {
                return environmentPath;
            }

            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Constants.CLIName, Constants.ResourcePackagesFolderName);
        }

        private static Version ParseSitefinityVersion(string sitefinityVersion)
        {
            if (string.IsNullOrWhiteSpace(sitefinityVersion) || !Version.TryParse(sitefinityVersion, out var version))
            {
                throw new ResourcePackagesException(string.Format(Constants.InvalidVersionMessage, sitefinityVersion));
            }

            return version;
        }

        private static Version ParseTagVersion(string tag)
        {
            if (tag == null || !tag.StartsWith(Constants.ResourcePackagesTagPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            var versionPart = tag.Substring(Constants.ResourcePackagesTagPrefix.Length);

            return Version.TryParse(versionPart, out var version) && version.ToString() == versionPart ? version : null;
        }

        private static string GetLatestTag(IEnumerable<string> tags, Version version)
        {
            return tags
                .Select(tag => new { Tag = tag, Version = ParseTagVersion(tag) })
                .Where(x => x.Version != null && x.Version.Major == version.Major && x.Version.Minor == version.Minor)
                .OrderByDescending(x => x.Version)
                .Select(x => x.Tag)
                .FirstOrDefault();
        }

        private string GetLatestCachedTagPath(Version version)
        {
            if (!Directory.Exists(CacheRootPath))
            {
                return null;
            }

            var cachedTags = Directory.GetDirectories(CacheRootPath).Select(Path.GetFileName);
            var latestTag = GetLatestTag(cachedTags, version);

            return latestTag != null ? Path.Combine(CacheRootPath, latestTag) : null;
        }

        private async Task<string> ResolveTagAsync(Version version)
        {
            var majorMinor = $"{version.Major}.{version.Minor}";
            _logger.LogInformation(string.Format(Constants.ResolvingResourcePackagesMessage, majorMinor));

            try
            {
                var url = string.Format(Constants.ResourcePackagesTagsUrl, version.Major, version.Minor);
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.UserAgent.ParseAdd(Constants.ResourcePackagesUserAgent);
                request.Headers.Accept.ParseAdd(Constants.GitHubApiAcceptHeader);

                using var response = await _httpClientFactory.CreateClient(Constants.ResourcePackagesHttpClientName).SendAsync(request);
                response.EnsureSuccessStatusCode();

                var content = await response.Content.ReadAsStringAsync();
                var tags = JArray.Parse(content)
                    .Select(gitRef => (string)gitRef[Constants.GitHubRefPropertyName])
                    .Where(gitRef => gitRef != null && gitRef.StartsWith(Constants.GitTagRefPrefix, StringComparison.Ordinal))
                    .Select(gitRef => gitRef.Substring(Constants.GitTagRefPrefix.Length));

                var latestTag = GetLatestTag(tags.Where(this.IsTagListed), version);
                if (latestTag != null)
                {
                    return latestTag;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is JsonException)
            {
                _logger.LogWarning(string.Format(Constants.ResourcePackagesTagLookupFailedMessage, ex.Message, majorMinor));
            }

            var fallbackTag = _configuration?[$"{Constants.ResourcePackagesFallbackTagsConfigSection}:{majorMinor}"];
            if (!string.IsNullOrWhiteSpace(fallbackTag))
            {
                if (GetLatestTag(new[] { fallbackTag }, version) == null)
                {
                    throw new ResourcePackagesException(string.Format(Constants.InvalidResourcePackagesTagMessage, fallbackTag, majorMinor));
                }

                if (!this.IsTagListed(fallbackTag))
                {
                    throw new ResourcePackagesException(string.Format(Constants.ResourcePackagesTagNotListedMessage, fallbackTag));
                }

                return fallbackTag;
            }

            throw new ResourcePackagesException(string.Format(Constants.ResourcePackagesNotFoundMessage, majorMinor));
        }

        private async Task DownloadAsync(string tag, string tagPath)
        {
            Directory.CreateDirectory(CacheRootPath);

            var tempPath = Path.Combine(CacheRootPath, $".tmp-{Guid.NewGuid():N}");
            var zipPath = $"{tempPath}.zip";
            var url = string.Format(Constants.ResourcePackagesArchiveUrl, tag);

            _logger.LogInformation(string.Format(Constants.DownloadingResourcePackagesMessage, tag, url));

            try
            {
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(this.GetPositiveConfigValue(Constants.ResourcePackagesDownloadTimeoutConfigKey, Constants.ResourcePackagesDefaultDownloadTimeoutSeconds))))
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    request.Headers.UserAgent.ParseAdd(Constants.ResourcePackagesUserAgent);

                    using var response = await _httpClientFactory.CreateClient(Constants.ResourcePackagesHttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                    response.EnsureSuccessStatusCode();

                    var maxDownloadSize = this.GetPositiveConfigValue(Constants.ResourcePackagesMaxDownloadSizeConfigKey, Constants.ResourcePackagesDefaultMaxDownloadSizeMB) * Constants.BytesPerMegabyte;
                    if (response.Content.Headers.ContentLength > maxDownloadSize)
                    {
                        throw new ResourcePackagesException(string.Format(Constants.ResourcePackagesTooLargeMessage, tag));
                    }

                    using var contentStream = await response.Content.ReadAsStreamAsync(timeout.Token);
                    using var fileStream = File.Create(zipPath);
                    await CopyWithLimitAsync(contentStream, fileStream, maxDownloadSize, tag, timeout.Token);
                }

                this.ExtractArchive(zipPath, tempPath, tag);

                var contentRoot = GetArchiveContentRoot(tempPath);
                this.VerifyChecksum(tag, contentRoot);
                this.MoveToCache(contentRoot, tagPath);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new ResourcePackagesException(string.Format(Constants.ResourcePackagesDownloadFailedMessage, tag, ex.Message), ex);
            }
            finally
            {
                TryDelete(zipPath, tempPath);
            }
        }

        internal static string ComputeContentHash(string directoryPath)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            var files = Directory.GetFiles(directoryPath, "*", SearchOption.AllDirectories)
                .Select(filePath => new { FilePath = filePath, RelativePath = Path.GetRelativePath(directoryPath, filePath).Replace('\\', '/') })
                .OrderBy(file => file.RelativePath, StringComparer.Ordinal);

            foreach (var file in files)
            {
                hash.AppendData(Encoding.UTF8.GetBytes(file.RelativePath + "\n"));
                hash.AppendData(SHA256.HashData(File.ReadAllBytes(file.FilePath)));
            }

            return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        }

        private string GetConfiguredChecksum(string tag) => _configuration?[$"{Constants.ResourcePackagesChecksumsConfigSection}:{tag}"];

        private bool IsTagListed(string tag) => this.GetConfiguredChecksum(tag) != null;

        private long GetPositiveConfigValue(string key, long defaultValue)
        {
            return long.TryParse(_configuration?[key], out var value) && value > 0 ? value : defaultValue;
        }

        private static async Task CopyWithLimitAsync(Stream source, Stream destination, long maxSize, string tag, CancellationToken cancellationToken)
        {
            var buffer = new byte[81920];
            long totalBytes = 0;
            int bytesRead;

            while ((bytesRead = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                totalBytes += bytesRead;
                if (totalBytes > maxSize)
                {
                    throw new ResourcePackagesException(string.Format(Constants.ResourcePackagesTooLargeMessage, tag));
                }

                await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
            }
        }

        private void ExtractArchive(string zipPath, string destinationPath, string tag)
        {
            var maxEntries = this.GetPositiveConfigValue(Constants.ResourcePackagesMaxArchiveEntriesConfigKey, Constants.ResourcePackagesDefaultMaxArchiveEntries);
            var maxExtractedSize = this.GetPositiveConfigValue(Constants.ResourcePackagesMaxExtractedSizeConfigKey, Constants.ResourcePackagesDefaultMaxExtractedSizeMB) * Constants.BytesPerMegabyte;

            using (var archive = ZipFile.OpenRead(zipPath))
            {
                if (archive.Entries.Count > maxEntries || archive.Entries.Sum(entry => entry.Length) > maxExtractedSize)
                {
                    throw new ResourcePackagesException(string.Format(Constants.ResourcePackagesTooLargeMessage, tag));
                }
            }

            ZipFile.ExtractToDirectory(zipPath, destinationPath);
        }

        private void VerifyChecksum(string tag, string contentPath)
        {
            var actualChecksum = ComputeContentHash(contentPath);
            var expectedChecksum = this.GetConfiguredChecksum(tag);

            if (expectedChecksum == null)
            {
                throw new ResourcePackagesException(string.Format(Constants.ResourcePackagesTagNotListedMessage, tag));
            }

            if (string.IsNullOrWhiteSpace(expectedChecksum))
            {
                _logger.LogWarning(string.Format(Constants.ResourcePackagesChecksumMissingMessage, tag, actualChecksum));
                return;
            }

            if (!string.Equals(expectedChecksum, actualChecksum, StringComparison.OrdinalIgnoreCase))
            {
                throw new ResourcePackagesException(string.Format(Constants.ResourcePackagesChecksumMismatchMessage, tag, expectedChecksum, actualChecksum));
            }
        }

        private void MoveToCache(string sourcePath, string tagPath)
        {
            string backupPath = null;
            if (Directory.Exists(tagPath))
            {
                backupPath = Path.Combine(CacheRootPath, $".old-{Guid.NewGuid():N}");
                Directory.Move(tagPath, backupPath);
            }

            try
            {
                Directory.Move(sourcePath, tagPath);
            }
            catch (IOException) when (Directory.Exists(tagPath))
            {
                // Another CLI instance has downloaded and verified the same packages concurrently.
            }
            catch
            {
                if (backupPath != null && !Directory.Exists(tagPath))
                {
                    Directory.Move(backupPath, tagPath);
                    backupPath = null;
                }

                throw;
            }
            finally
            {
                TryDelete(null, backupPath);
            }
        }

        private static string GetArchiveContentRoot(string extractedPath)
        {
            var directories = Directory.GetDirectories(extractedPath);
            var hasRootFiles = Directory.GetFiles(extractedPath).Length > 0;

            return directories.Length == 1 && !hasRootFiles ? directories[0] : extractedPath;
        }

        private void TryDelete(string filePath, string directoryPath)
        {
            try
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }

                Utils.RemoveDir(directoryPath);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _logger.LogDebug(ex.Message);
            }
        }
    }
}
