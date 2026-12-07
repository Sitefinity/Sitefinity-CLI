using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Sitefinity_CLI.PackageManagement.Implementations;

namespace Sitefinity_CLI.Tests.UpgradeCommandTests.SitefinityPackageManagerTests
{
    [TestClass]
    public class PackagesFolderResolver_Should
    {
        private string rootDirectory;
        private string solutionDirectory;

        [TestInitialize]
        public void Initialize()
        {
            this.rootDirectory = Path.Combine(Path.GetTempPath(), $"PackagesFolderResolverTests_{Guid.NewGuid()}");
            this.solutionDirectory = Path.Combine(this.rootDirectory, "Repro", "Utilities");
            Directory.CreateDirectory(this.solutionDirectory);
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (Directory.Exists(this.rootDirectory))
            {
                Directory.Delete(this.rootDirectory, true);
            }
        }

        [TestMethod]
        public void ReturnSolutionPackagesFolder_When_RepositoryPathIsNotConfigured()
        {
            WriteNuGetConfig(this.solutionDirectory, repositoryPath: null);

            string result = PackagesFolderResolver.GetPackagesFolderPath(this.solutionDirectory);

            Assert.AreEqual(Path.Combine(this.solutionDirectory, Constants.PackagesFolderName), result, true);
        }

        [TestMethod]
        public void ResolveRelativeRepositoryPath_AgainstSolutionLevelNuGetConfig()
        {
            WriteNuGetConfig(this.solutionDirectory, @"..\SharedPackages");

            string result = PackagesFolderResolver.GetPackagesFolderPath(this.solutionDirectory);

            Assert.AreEqual(Path.Combine(this.rootDirectory, "Repro", "SharedPackages"), result, true);
        }

        [TestMethod]
        public void ResolveRelativeRepositoryPath_AgainstParentDirectoryNuGetConfig()
        {
            string parentDirectory = Path.GetDirectoryName(this.solutionDirectory);
            WriteNuGetConfig(parentDirectory, "ReferencesOLD");

            string result = PackagesFolderResolver.GetPackagesFolderPath(this.solutionDirectory);

            Assert.AreEqual(Path.Combine(parentDirectory, "ReferencesOLD"), result, true);
        }

        [TestMethod]
        public void PreferRepositoryPath_FromNuGetConfigClosestToSolution()
        {
            WriteNuGetConfig(Path.GetDirectoryName(this.solutionDirectory), "ParentPackages");
            WriteNuGetConfig(this.solutionDirectory, "SolutionPackages");

            string result = PackagesFolderResolver.GetPackagesFolderPath(this.solutionDirectory);

            Assert.AreEqual(Path.Combine(this.solutionDirectory, "SolutionPackages"), result, true);
        }

        [TestMethod]
        public void ReturnAbsoluteRepositoryPath()
        {
            string absolutePath = Path.Combine(this.rootDirectory, "Absolute", "Packages");
            WriteNuGetConfig(this.solutionDirectory, absolutePath);

            string result = PackagesFolderResolver.GetPackagesFolderPath(this.solutionDirectory);

            Assert.AreEqual(absolutePath, result, true);
        }

        [TestMethod]
        public void ReadRepositoryPath_FromSpecificNuGetConfig()
        {
            string customConfigDirectory = Path.Combine(this.rootDirectory, "CustomConfig");
            Directory.CreateDirectory(customConfigDirectory);
            string customConfigPath = WriteNuGetConfig(customConfigDirectory, "CustomPackages");

            Assert.AreEqual(Path.Combine(customConfigDirectory, "CustomPackages"), PackagesFolderResolver.GetRepositoryPath(customConfigPath), true);
            Assert.IsNull(PackagesFolderResolver.GetRepositoryPath(WriteNuGetConfig(this.solutionDirectory, repositoryPath: null)));
        }

        private static string WriteNuGetConfig(string directory, string repositoryPath)
        {
            string config = repositoryPath == null
                ? string.Empty
                : $"<config><add key=\"repositoryPath\" value=\"{repositoryPath}\" /></config>";

            string path = Path.Combine(directory, "NuGet.Config");
            File.WriteAllText(path, $"<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration>{config}</configuration>");

            return path;
        }
    }
}
