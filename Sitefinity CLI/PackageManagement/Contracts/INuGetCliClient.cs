namespace Sitefinity_CLI.PackageManagement.Contracts
{
    internal interface INuGetCliClient
    {
        void InstallPackage(string packageId, string version, string solutionDirectory, string outputDirectory, string nugetConfigPath);

        void Restore(string solutionFilePath);
    }
}
