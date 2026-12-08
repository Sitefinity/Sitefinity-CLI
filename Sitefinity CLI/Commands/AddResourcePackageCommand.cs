using McMaster.Extensions.CommandLineUtils;
using Microsoft.Extensions.Logging;
using Sitefinity_CLI.Enums;
using Sitefinity_CLI.Exceptions;
using Sitefinity_CLI.Services.Contracts;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Sitefinity_CLI.Commands
{
    [Command(Constants.AddResourcePackageCommandName, Description = "Adds a new resource package to the current project.", FullName = Constants.AddResourcePackageCommandFullName)]
    internal class AddResourcePackageCommand : CommandBase
    {
        [Option(Constants.TemplateNameOptionTemplate, Constants.TemplateNameOptionDescription + Constants.DefaultResourcePackageName, CommandOptionType.SingleValue)]
        [DefaultValue(Constants.DefaultResourcePackageName)]
        public override string TemplateName { get; set; }

        [Option(Constants.RefreshOptionTemplate, Constants.RefreshResourcePackagesOptionDescription, CommandOptionType.NoValue)]
        public bool Refresh { get; set; }

        private readonly IResourcePackageProvider _resourcePackageProvider;

        public AddResourcePackageCommand(ILogger<object> logger, IResourcePackageProvider resourcePackageProvider) : base(logger)
        {
            _resourcePackageProvider = resourcePackageProvider;
        }

        public override int OnExecute(CommandLineApplication config)
        {
            if (base.OnExecute(config) == 1)
            {
                return (int)ExitCode.GeneralError;
            }

            if (!IsValidTemplateName(this.TemplateName))
            {
                Utils.WriteLine(string.Format(Constants.InvalidTemplateNameMessage, this.TemplateName), ConsoleColor.Red);
                return (int)ExitCode.GeneralError;
            }

            if (!System.Version.TryParse(this.Version, out _))
            {
                Utils.WriteLine(string.Format(Constants.InvalidVersionMessage, this.Version), ConsoleColor.Red);
                return (int)ExitCode.GeneralError;
            }

            var customResourcePackagesPath = Path.Combine(this.CurrentPath, Constants.TemplatesFolderName, this.Version, Constants.ResourcePackageTemplatesFolderName);
            var templatePackageFolderPath = Path.Combine(customResourcePackagesPath, this.TemplateName);

            if (!Directory.Exists(templatePackageFolderPath))
            {
                string resourcePackagesPath;
                try
                {
                    resourcePackagesPath = _resourcePackageProvider.GetResourcePackagesPathAsync(this.Version, this.Refresh).GetAwaiter().GetResult();
                }
                catch (ResourcePackagesException ex)
                {
                    Utils.WriteLine(ex.Message, ConsoleColor.Red);
                    return (int)ExitCode.GeneralError;
                }

                templatePackageFolderPath = Path.Combine(resourcePackagesPath, this.TemplateName);

                if (!Directory.Exists(templatePackageFolderPath))
                {
                    var availablePackages = _resourcePackageProvider.GetPackageNames(customResourcePackagesPath)
                        .Concat(_resourcePackageProvider.GetPackageNames(resourcePackagesPath))
                        .Distinct(StringComparer.OrdinalIgnoreCase);

                    Utils.WriteLine(string.Format(Constants.TemplateNotFoundMessage, config.FullName, templatePackageFolderPath), ConsoleColor.Red);
                    Utils.WriteLine(string.Format(Constants.AvailableResourcePackagesMessage, string.Join(", ", availablePackages)), ConsoleColor.Yellow);
                    return (int)ExitCode.GeneralError;
                }
            }

            var resourcePackagesFolderPath = Path.Combine(this.ProjectRootPath, Constants.ResourcePackagesFolderName);
            var newResourcePackagePath = Path.Combine(resourcePackagesFolderPath, this.SanitizedName);

            Directory.CreateDirectory(resourcePackagesFolderPath);

            if (Directory.Exists(newResourcePackagePath))
            {
                Utils.WriteLine(string.Format(Constants.ResourceExistsMessage, config.FullName, this.SanitizedName, newResourcePackagePath), ConsoleColor.Red);
                return (int)ExitCode.GeneralError;
            }

            var directortyInfo = Directory.CreateDirectory(newResourcePackagePath);

            foreach (string dirPath in Directory.GetDirectories(templatePackageFolderPath, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(dirPath.Replace(templatePackageFolderPath, newResourcePackagePath));

            foreach (string filePath in Directory.GetFiles(templatePackageFolderPath, "*.*", SearchOption.AllDirectories))
            {
                var newFilePath = filePath.Replace(templatePackageFolderPath, newResourcePackagePath);
                File.Copy(filePath, filePath.Replace(templatePackageFolderPath, newResourcePackagePath));
                this.AddSignToFile(newFilePath);
            }

            Utils.WriteLine(string.Format(Constants.ResourcePackageCreatedMessage, directortyInfo.Name, newResourcePackagePath), ConsoleColor.Green);
            Utils.WriteLine(Constants.AddFilesToProjectMessage, ConsoleColor.Yellow);

            return (int)ExitCode.OK;
        }

        private static bool IsValidTemplateName(string templateName)
        {
            return !string.IsNullOrWhiteSpace(templateName) &&
                templateName != "." &&
                templateName != ".." &&
                templateName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        private string SanitizedName
        {
            get
            {
                if (string.IsNullOrEmpty(this.sanitizedName))
                {
                    this.sanitizedName = this.GetSanitizedName(this.Name);
                }

                return this.sanitizedName;
            }
        }

        private string GetSanitizedName(string name)
        {
            if (char.IsDigit(name[0]))
                name = "_" + name;

            for (int i = 0; i < name.Length; i++)
            {
                UnicodeCategory cat = char.GetUnicodeCategory(name[i]);

                if ((!this.allowedCharacterCategories.Contains(cat))
                    && (name[i] != '.') && (name[i] != '_'))
                {
                    name = name.Replace(name[i], '_');
                }
            }

            return name;
        }

        private List<UnicodeCategory> allowedCharacterCategories = new List<UnicodeCategory>
        {   
            UnicodeCategory.UppercaseLetter,
            UnicodeCategory.LowercaseLetter,
            UnicodeCategory.OtherLetter,
            UnicodeCategory.ConnectorPunctuation,
            UnicodeCategory.ModifierLetter,
            UnicodeCategory.NonSpacingMark,
            UnicodeCategory.SpacingCombiningMark,
            UnicodeCategory.TitlecaseLetter,
            UnicodeCategory.Format,
            UnicodeCategory.LetterNumber,
            UnicodeCategory.DecimalDigitNumber 
        };

        private string sanitizedName;
    }
}
