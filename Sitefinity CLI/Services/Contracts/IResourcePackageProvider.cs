using System.Collections.Generic;
using System.Threading.Tasks;

namespace Sitefinity_CLI.Services.Contracts
{
    internal interface IResourcePackageProvider
    {
        string CacheRootPath { get; }

        /// <summary>
        /// Returns the local folder containing the resource packages for the given Sitefinity CMS version (major.minor),
        /// downloading them from the feather-packages repository when they are not cached or when <paramref name="refresh"/> is set.
        /// </summary>
        Task<string> GetResourcePackagesPathAsync(string sitefinityVersion, bool refresh = false);

        IEnumerable<string> GetPackageNames(string resourcePackagesPath);
    }
}
