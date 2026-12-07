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

            return Version.TryParse(tag.Substring(Constants.ResourcePackagesTagPrefix.Length), out var version) ? version : null;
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

                var latestTag = GetLatestTag(tags, version);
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
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    request.Headers.UserAgent.ParseAdd(Constants.ResourcePackagesUserAgent);

                    using var response = await _httpClientFactory.CreateClient(Constants.ResourcePackagesHttpClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                    response.EnsureSuccessStatusCode();

                    using var fileStream = File.Create(zipPath);
                    await response.Content.CopyToAsync(fileStream);
                }

                ZipFile.ExtractToDirectory(zipPath, tempPath);

                Utils.RemoveDir(tagPath);
                Directory.Move(GetArchiveContentRoot(tempPath), tagPath);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is InvalidDataException)
            {
                throw new ResourcePackagesException(string.Format(Constants.ResourcePackagesDownloadFailedMessage, tag, ex.Message), ex);
            }
            catch (IOException) when (Directory.Exists(tagPath))
            {
                // Another CLI instance has downloaded the same packages concurrently.
            }
            finally
            {
                TryDelete(zipPath, tempPath);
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
