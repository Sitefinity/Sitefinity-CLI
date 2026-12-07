using McMaster.Extensions.CommandLineUtils;
using Sitefinity_CLI.Enums;
using Sitefinity_CLI.Exceptions;
using Sitefinity_CLI.Services.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Sitefinity_CLI.Commands
{
    [HelpOption]
    [Command(Constants.DownloadResourcePackagesCommandName, Description = "Downloads the resource packages into the local cache, so they are available for 'sf add package'.")]
    internal class DownloadResourcePackagesCommand
    {
        [Option("-v|--version", Constants.DownloadResourcePackagesVersionOptionDescription, CommandOptionType.SingleValue)]
        public string Version { get; set; }

        [Option(Constants.AllOptionTemplate, Constants.DownloadAllResourcePackagesOptionDescription, CommandOptionType.NoValue)]
        public bool All { get; set; }

        [Option(Constants.RefreshOptionTemplate, Constants.RefreshResourcePackagesOptionDescription, CommandOptionType.NoValue)]
        public bool Refresh { get; set; }

        private readonly IResourcePackageProvider _resourcePackageProvider;

        public DownloadResourcePackagesCommand(IResourcePackageProvider resourcePackageProvider)
        {
            _resourcePackageProvider = resourcePackageProvider;
        }

        protected async Task<int> OnExecuteAsync(CommandLineApplication app)
        {
            var exitCode = ExitCode.OK;

            foreach (var version in this.GetVersions())
            {
                try
                {
                    var path = await _resourcePackageProvider.GetResourcePackagesPathAsync(version, this.Refresh);
                    Utils.WriteLine(string.Format(Constants.ResourcePackagesAvailableMessage, version, path), ConsoleColor.Green);
                }
                catch (ResourcePackagesException ex)
                {
                    Utils.WriteLine(ex.Message, ConsoleColor.Red);
                    exitCode = ExitCode.GeneralError;
                }
            }

            return (int)exitCode;
        }

        private IEnumerable<string> GetVersions()
        {
            if (this.All)
            {
                return Utils.GetTemplatesVersions();
            }

            return new[] { this.Version ?? Utils.GetTemplatesVersions().Last() };
        }
    }
}
