using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Sitefinity_CLI.Exceptions;
using Sitefinity_CLI.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Sitefinity_CLI.Tests.ResourcePackageProviderTests
{
    [TestClass]
    public class ResourcePackageProvider_Should
    {
        private const string TagsUrl = "https://api.github.com/repos/Sitefinity/feather-packages/git/matching-refs/tags/v.15.4.";
        private const string ArchiveUrlFormat = "https://github.com/Sitefinity/feather-packages/archive/refs/tags/{0}.zip";

        private static readonly string[] DefaultListedTags = { "v.15.4.8600.0", "v.15.4.8637.0", "v.15.4.8642.0" };

        private string _cachePath;
        private FakeHttpMessageHandler _handler;

        [TestInitialize]
        public void Initialize()
        {
            _cachePath = Path.Combine(Path.GetTempPath(), $"sf-cli-tests-{Guid.NewGuid():N}");
            _handler = new FakeHttpMessageHandler();
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (Directory.Exists(_cachePath))
            {
                Directory.Delete(_cachePath, true);
            }
        }

        [TestMethod]
        public async Task DownloadLatestTag_When_CacheIsEmpty()
        {
            _handler.Responses[TagsUrl] = () => Json(Refs("v.15.4.8600.0", "v.15.4.8642.0", "v.15.4.8637.0", "v.15.40.9000.0"));
            _handler.Responses[string.Format(ArchiveUrlFormat, "v.15.4.8642.0")] = () => Zip("v.15.4.8642.0");

            var provider = this.CreateProvider();
            var path = await provider.GetResourcePackagesPathAsync("15.4");

            Assert.AreEqual(Path.Combine(_cachePath, "v.15.4.8642.0"), path);
            Assert.IsTrue(File.Exists(Path.Combine(path, "Bootstrap5", "README.md")));
            CollectionAssert.AreEqual(new[] { "Bootstrap5", "Minimal" }, provider.GetPackageNames(path).ToArray());
            CollectionAssert.AreEqual(new[] { "v.15.4.8642.0" }, Directory.GetFileSystemEntries(_cachePath).Select(Path.GetFileName).ToArray());
        }

        [TestMethod]
        public async Task UseCache_When_PackagesAreAlreadyDownloaded()
        {
            Directory.CreateDirectory(Path.Combine(_cachePath, "v.15.4.8600.0", "Bootstrap5"));
            Directory.CreateDirectory(Path.Combine(_cachePath, "v.15.4.8642.0", "Bootstrap5"));

            var path = await this.CreateProvider().GetResourcePackagesPathAsync("15.4");

            Assert.AreEqual(Path.Combine(_cachePath, "v.15.4.8642.0"), path);
            Assert.AreEqual(0, _handler.RequestedUrls.Count);
        }

        [TestMethod]
        public async Task DownloadNewerTag_When_RefreshIsRequested()
        {
            Directory.CreateDirectory(Path.Combine(_cachePath, "v.15.4.8600.0", "Bootstrap5"));
            _handler.Responses[TagsUrl] = () => Json(Refs("v.15.4.8600.0", "v.15.4.8642.0"));
            _handler.Responses[string.Format(ArchiveUrlFormat, "v.15.4.8642.0")] = () => Zip("v.15.4.8642.0");

            var path = await this.CreateProvider().GetResourcePackagesPathAsync("15.4", refresh: true);

            Assert.AreEqual(Path.Combine(_cachePath, "v.15.4.8642.0"), path);
            Assert.IsTrue(File.Exists(Path.Combine(path, "Bootstrap5", "README.md")));
        }

        [TestMethod]
        public async Task UseFallbackTag_When_GitHubApiFails()
        {
            _handler.Responses[TagsUrl] = () => new HttpResponseMessage(HttpStatusCode.Forbidden);
            _handler.Responses[string.Format(ArchiveUrlFormat, "v.15.4.8600.0")] = () => Zip("v.15.4.8600.0");

            var path = await this.CreateProvider(fallbackTag: "v.15.4.8600.0").GetResourcePackagesPathAsync("15.4");

            Assert.AreEqual(Path.Combine(_cachePath, "v.15.4.8600.0"), path);
            Assert.IsTrue(File.Exists(Path.Combine(path, "Bootstrap5", "README.md")));
        }

        [TestMethod]
        public async Task ThrowWhen_NoTagIsFoundAndNoFallbackIsConfigured()
        {
            _handler.Responses[TagsUrl] = () => Json("[]");

            await Assert.ThrowsExceptionAsync<ResourcePackagesException>(() => this.CreateProvider().GetResourcePackagesPathAsync("15.4"));
        }

        [TestMethod]
        public async Task ThrowAndLeaveNoPartialCache_When_DownloadFails()
        {
            _handler.Responses[TagsUrl] = () => Json(Refs("v.15.4.8642.0"));
            _handler.Responses[string.Format(ArchiveUrlFormat, "v.15.4.8642.0")] = () => new HttpResponseMessage(HttpStatusCode.NotFound);

            await Assert.ThrowsExceptionAsync<ResourcePackagesException>(() => this.CreateProvider().GetResourcePackagesPathAsync("15.4"));

            Assert.AreEqual(0, Directory.GetFileSystemEntries(_cachePath).Length);
        }

        [TestMethod]
        public async Task ThrowAndLeaveNoCache_When_ChecksumDoesNotMatch()
        {
            _handler.Responses[TagsUrl] = () => Json(Refs("v.15.4.8642.0"));
            _handler.Responses[string.Format(ArchiveUrlFormat, "v.15.4.8642.0")] = () => Zip("v.15.4.8642.0");

            var provider = this.CreateProvider(checksums: new Dictionary<string, string> { ["v.15.4.8642.0"] = new string('0', 64) });

            await Assert.ThrowsExceptionAsync<ResourcePackagesException>(() => provider.GetResourcePackagesPathAsync("15.4"));
            Assert.AreEqual(0, Directory.GetFileSystemEntries(_cachePath).Length);
        }

        [TestMethod]
        public async Task DownloadPackages_When_ChecksumMatches()
        {
            _handler.Responses[TagsUrl] = () => Json(Refs("v.15.4.8642.0"));
            _handler.Responses[string.Format(ArchiveUrlFormat, "v.15.4.8642.0")] = () => Zip("v.15.4.8642.0");

            var provider = this.CreateProvider(checksums: new Dictionary<string, string> { ["v.15.4.8642.0"] = ExpectedZipContentHash() });
            var path = await provider.GetResourcePackagesPathAsync("15.4");

            Assert.IsTrue(File.Exists(Path.Combine(path, "Bootstrap5", "README.md")));
        }

        [TestMethod]
        public async Task ReplaceCachedTag_When_RefreshDownloadsSameTag()
        {
            var tagPath = Path.Combine(_cachePath, "v.15.4.8642.0");
            Directory.CreateDirectory(tagPath);
            File.WriteAllText(Path.Combine(tagPath, "stale.txt"), "stale");
            _handler.Responses[TagsUrl] = () => Json(Refs("v.15.4.8642.0"));
            _handler.Responses[string.Format(ArchiveUrlFormat, "v.15.4.8642.0")] = () => Zip("v.15.4.8642.0");

            await this.CreateProvider().GetResourcePackagesPathAsync("15.4", refresh: true);

            Assert.IsFalse(File.Exists(Path.Combine(tagPath, "stale.txt")));
            Assert.IsTrue(File.Exists(Path.Combine(tagPath, "Bootstrap5", "README.md")));
            CollectionAssert.AreEqual(new[] { "v.15.4.8642.0" }, Directory.GetFileSystemEntries(_cachePath).Select(Path.GetFileName).ToArray());
        }

        [TestMethod]
        public async Task ThrowWhen_FallbackTagIsInvalid()
        {
            _handler.Responses[TagsUrl] = () => new HttpResponseMessage(HttpStatusCode.Forbidden);

            await Assert.ThrowsExceptionAsync<ResourcePackagesException>(() => this.CreateProvider(fallbackTag: @"v.15.4\..\..\..").GetResourcePackagesPathAsync("15.4"));

            CollectionAssert.AreEqual(new[] { TagsUrl }, _handler.RequestedUrls);
        }

        [TestMethod]
        public async Task IgnoreTagsNotListedInChecksums_When_ResolvingLatestTag()
        {
            _handler.Responses[TagsUrl] = () => Json(Refs("v.15.4.8637.0", "v.15.4.8642.0"));
            _handler.Responses[string.Format(ArchiveUrlFormat, "v.15.4.8637.0")] = () => Zip("v.15.4.8637.0");

            var provider = this.CreateProvider(checksums: new Dictionary<string, string> { ["v.15.4.8637.0"] = string.Empty });
            var path = await provider.GetResourcePackagesPathAsync("15.4");

            Assert.AreEqual(Path.Combine(_cachePath, "v.15.4.8637.0"), path);
            CollectionAssert.DoesNotContain(_handler.RequestedUrls, string.Format(ArchiveUrlFormat, "v.15.4.8642.0"));
        }

        [TestMethod]
        public async Task ThrowWhen_FallbackTagIsNotListedInChecksums()
        {
            _handler.Responses[TagsUrl] = () => new HttpResponseMessage(HttpStatusCode.Forbidden);

            var provider = this.CreateProvider(fallbackTag: "v.15.4.8600.0", checksums: new Dictionary<string, string> { ["v.15.4.8642.0"] = string.Empty });

            await Assert.ThrowsExceptionAsync<ResourcePackagesException>(() => provider.GetResourcePackagesPathAsync("15.4"));
            CollectionAssert.AreEqual(new[] { TagsUrl }, _handler.RequestedUrls);
        }

        [TestMethod]
        public async Task ThrowWhen_ArchiveExceedsConfiguredMaxDownloadSize()
        {
            _handler.Responses[TagsUrl] = () => Json(Refs("v.15.4.8642.0"));
            _handler.Responses[string.Format(ArchiveUrlFormat, "v.15.4.8642.0")] = () =>
            {
                var response = Zip("v.15.4.8642.0");
                response.Content.Headers.ContentLength = Constants.BytesPerMegabyte + 1;
                return response;
            };

            var provider = this.CreateProvider(limits: new Dictionary<string, string> { [Constants.ResourcePackagesMaxDownloadSizeConfigKey] = "1" });

            await Assert.ThrowsExceptionAsync<ResourcePackagesException>(() => provider.GetResourcePackagesPathAsync("15.4"));
            Assert.AreEqual(0, Directory.GetFileSystemEntries(_cachePath).Length);
        }

        [TestMethod]
        public async Task ThrowWhen_ArchiveExceedsConfiguredMaxEntries()
        {
            _handler.Responses[TagsUrl] = () => Json(Refs("v.15.4.8642.0"));
            _handler.Responses[string.Format(ArchiveUrlFormat, "v.15.4.8642.0")] = () => Zip("v.15.4.8642.0");

            var provider = this.CreateProvider(limits: new Dictionary<string, string> { [Constants.ResourcePackagesMaxArchiveEntriesConfigKey] = "2" });

            await Assert.ThrowsExceptionAsync<ResourcePackagesException>(() => provider.GetResourcePackagesPathAsync("15.4"));
            Assert.AreEqual(0, Directory.GetFileSystemEntries(_cachePath).Length);
        }

        [TestMethod]
        public async Task ThrowWhen_DownloadExceedsConfiguredTimeout()
        {
            _handler.Responses[TagsUrl] = () => Json(Refs("v.15.4.8642.0"));
            _handler.HangOnArchiveRequests = true;

            var provider = this.CreateProvider(limits: new Dictionary<string, string> { [Constants.ResourcePackagesDownloadTimeoutConfigKey] = "1" });

            await Assert.ThrowsExceptionAsync<ResourcePackagesException>(() => provider.GetResourcePackagesPathAsync("15.4"));
            Assert.AreEqual(0, Directory.GetFileSystemEntries(_cachePath).Length);
        }

        private ResourcePackageProvider CreateProvider(string fallbackTag = null, Dictionary<string, string> checksums = null, Dictionary<string, string> limits = null)
        {
            var settings = new Dictionary<string, string>
            {
                [Constants.ResourcePackagesCachePathConfigKey] = _cachePath
            };

            foreach (var limit in limits ?? new Dictionary<string, string>())
            {
                settings[limit.Key] = limit.Value;
            }

            if (fallbackTag != null)
            {
                settings[$"{Constants.ResourcePackagesFallbackTagsConfigSection}:15.4"] = fallbackTag;
            }

            foreach (var checksum in checksums ?? DefaultListedTags.ToDictionary(tag => tag, tag => string.Empty))
            {
                settings[$"{Constants.ResourcePackagesChecksumsConfigSection}:{checksum.Key}"] = checksum.Value;
            }

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

            return new ResourcePackageProvider(new FakeHttpClientFactory(_handler), configuration, NullLogger<ResourcePackageProvider>.Instance);
        }

        private static string Refs(params string[] tags)
        {
            return "[" + string.Join(",", tags.Select(tag => $"{{\"ref\":\"refs/tags/{tag}\"}}")) + "]";
        }

        private static HttpResponseMessage Json(string content)
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(content, Encoding.UTF8, "application/json") };
        }

        private static readonly string[] ZipEntryNames = { "README.md", "Bootstrap5/README.md", "Minimal/README.md" };

        private static HttpResponseMessage Zip(string tag)
        {
            var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                foreach (var entryName in ZipEntryNames)
                {
                    using var writer = new StreamWriter(archive.CreateEntry($"feather-packages-{tag}/{entryName}").Open());
                    writer.Write(entryName);
                }
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(stream.ToArray()) };
        }

        private static string ExpectedZipContentHash()
        {
            var directoryPath = Path.Combine(Path.GetTempPath(), $"sf-cli-hash-{Guid.NewGuid():N}");
            try
            {
                foreach (var entryName in ZipEntryNames)
                {
                    var filePath = Path.Combine(directoryPath, entryName);
                    Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                    File.WriteAllText(filePath, entryName);
                }

                return ResourcePackageProvider.ComputeContentHash(directoryPath);
            }
            finally
            {
                Directory.Delete(directoryPath, true);
            }
        }

        private class FakeHttpMessageHandler : HttpMessageHandler
        {
            public Dictionary<string, Func<HttpResponseMessage>> Responses { get; } = new Dictionary<string, Func<HttpResponseMessage>>();

            public List<string> RequestedUrls { get; } = new List<string>();

            public bool HangOnArchiveRequests { get; set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var url = request.RequestUri.ToString();
                this.RequestedUrls.Add(url);

                if (this.HangOnArchiveRequests && url.EndsWith(".zip", StringComparison.Ordinal))
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }

                return this.Responses.TryGetValue(url, out var factory) ? factory() : new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        }

        private class FakeHttpClientFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;

            public FakeHttpClientFactory(HttpMessageHandler handler)
            {
                _handler = handler;
            }

            public HttpClient CreateClient(string name) => new HttpClient(_handler, false);
        }
    }
}
