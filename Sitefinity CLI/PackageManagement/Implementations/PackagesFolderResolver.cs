using System;
using System.IO;
using NuGet.Configuration;

namespace Sitefinity_CLI.PackageManagement.Implementations
{
    /// <summary>
    /// Resolves the packages.config repository folder the same way Visual Studio's NuGet does
    /// (see NuGet.PackageManagement.PackagesFolderPathUtility and VSSettings).
    /// </summary>
    internal static class PackagesFolderResolver
    {
        public static string GetPackagesFolderPath(string solutionDirectory)
        {
            if (string.IsNullOrEmpty(solutionDirectory))
            {
                throw new ArgumentException("Solution directory cannot be null or empty.", nameof(solutionDirectory));
            }

            // Visual Studio uses <solutionDir>\.nuget as the settings root, so NuGet.Config files are read from
            // there, the solution directory, every parent directory, the user profile and the machine-wide folder.
            string settingsRoot = Path.Combine(solutionDirectory, NuGetConstants.NuGetSolutionSettingsFolder);
            ISettings settings = Settings.LoadDefaultSettings(settingsRoot, configFileName: null, machineWideSettings: new XPlatMachineWideSetting());

            return GetPackagesFolderPath(solutionDirectory, settings);
        }

        public static string GetPackagesFolderPath(string solutionDirectory, ISettings settings)
        {
            string repositoryPath = GetRepositoryPath(settings);

            return repositoryPath ?? Path.GetFullPath(Path.Combine(solutionDirectory, Constants.PackagesFolderName));
        }

        public static string GetRepositoryPath(string nugetConfigFilePath)
        {
            if (string.IsNullOrEmpty(nugetConfigFilePath) || !File.Exists(nugetConfigFilePath))
            {
                return null;
            }

            return GetRepositoryPath(Settings.LoadSpecificSettings(null, nugetConfigFilePath));
        }

        private static string GetRepositoryPath(ISettings settings)
        {
            // Relative values are resolved against the directory of the NuGet.Config that defines them.
            string repositoryPath = SettingsUtility.GetRepositoryPath(settings);
            if (string.IsNullOrEmpty(repositoryPath))
            {
                return null;
            }

            return Path.GetFullPath(Uri.UnescapeDataString(repositoryPath.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)));
        }
    }
}
