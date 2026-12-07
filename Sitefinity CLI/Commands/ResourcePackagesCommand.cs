using McMaster.Extensions.CommandLineUtils;

namespace Sitefinity_CLI.Commands
{
    [HelpOption]
    [Command(Constants.ResourcePackagesCommandName, Description = "Manage the resource packages downloaded from https://github.com/Sitefinity/feather-packages.")]
    [Subcommand(typeof(DownloadResourcePackagesCommand))]
    internal class ResourcePackagesCommand
    {
        protected int OnExecute(CommandLineApplication app)
        {
            app.ShowHelp();
            return 1;
        }
    }
}
