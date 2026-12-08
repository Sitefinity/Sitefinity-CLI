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

        private ResourcePackageProvider CreateProvider(string fallbackTag = null)
        {
            var settings = new Dictionary<string, string>
            {
                [Constants.ResourcePackagesCachePathConfigKey] = _cachePath
            };

            if (fallbackTag != null)
            {
                settings[$"{Constants.ResourcePackagesFallbackTagsConfigSection}:15.4"] = fallbackTag;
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

        private static HttpResponseMessage Zip(string tag)
        {
            var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                foreach (var entryName in new[] { "README.md", "Bootstrap5/README.md", "Minimal/README.md" })
                {
                    using var writer = new StreamWriter(archive.CreateEntry($"feather-packages-{tag}/{entryName}").Open());
                    writer.Write(entryName);
                }
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(stream.ToArray()) };
        }

        private class FakeHttpMessageHandler : HttpMessageHandler
        {
            public Dictionary<string, Func<HttpResponseMessage>> Responses { get; } = new Dictionary<string, Func<HttpResponseMessage>>();

            public List<string> RequestedUrls { get; } = new List<string>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var url = request.RequestUri.ToString();
                this.RequestedUrls.Add(url);

                var response = this.Responses.TryGetValue(url, out var factory) ? factory() : new HttpResponseMessage(HttpStatusCode.NotFound);
                return Task.FromResult(response);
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
