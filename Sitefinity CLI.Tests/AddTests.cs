using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Sitefinity_CLI.Tests
{
    [TestClass]
    public class AddTests
    {
        private static readonly string ResourcePackagesCachePath = Path.Combine(Directory.GetCurrentDirectory(), "ResourcePackagesCache");

        private List<string> testedTemplateVersions;

        private Dictionary<string, string> testFolderPaths;
        private string workingDirectory;

        [ClassInitialize]
        public static void ClassInitialize(TestContext context)
        {
            // Download the resource packages for every supported version once, so the tests below work against the cache
            var process = CreateNewProcess(GetWorkingDirectory());
            process.StartInfo.Arguments = $"/C dotnet sf.dll {Constants.ResourcePackagesCommandName} {Constants.DownloadResourcePackagesCommandName} {Constants.AllOptionTemplate}";
            process.Start();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();

            Assert.AreEqual(0, process.ExitCode, output);
        }

        [TestInitialize]
        public void Initialize()
        {
            var currenPath = Directory.GetCurrentDirectory();
            this.workingDirectory = GetWorkingDirectory();
            CultureInfo cultureInfo = (CultureInfo)CultureInfo.CurrentCulture.Clone();
            this.testedTemplateVersions = this.GetAllTemplatesVersions(cultureInfo).Select(x => x.ToString("n1", cultureInfo)).ToList();

            // create Test folders, where file will be created. They will be deleted afterwards the test ends 
            testFolderPaths = new Dictionary<string, string>();
            foreach (var templatesVersion in testedTemplateVersions)
            {
                var testFolderPath = Path.Combine(currenPath, $"Test {templatesVersion}");
                Directory.CreateDirectory(testFolderPath);
                this.testFolderPaths.Add(templatesVersion, testFolderPath);
            }
        }

        [TestCleanup]
        public void Cleanup()
        {
            foreach (var templatesVersion in testedTemplateVersions)
            {
                Directory.Delete(this.testFolderPaths[templatesVersion], true);
            }
        }

        [TestMethod]
        public void AddResourcePackageTest()
        {
            var resourceName = "Test";

            foreach (var templatesVersion in testedTemplateVersions)
            {
                var process = ExecuteCommand(
                    commandName: Constants.AddResourcePackageCommandName,
                    resourceName: resourceName,
                    templatesVersion: templatesVersion);

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                // Answer to the prompt that says Sitefinity project is not recognized
                myStreamWriter.WriteLine("y");

                // No package name is passed as an argument so we can check if the default template for the respective version will be used
                myStreamWriter.WriteLine("");
                process.WaitForExit();

                // Check output string to verify message
                var expectedFolderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.ResourcePackagesFolderName, resourceName);
                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();
                expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);

                var defaultTemplateForVersion = this.GetDefaultResourcePackage(templatesVersion);
                expectedOutputString.Append($"Enter the name of the Resource package you want to replicate: [{defaultTemplateForVersion}] ");
                expectedOutputString.AppendLine(string.Format(Constants.ResourcePackageCreatedMessage, resourceName, expectedFolderPath));
                expectedOutputString.AppendLine(Constants.AddFilesToProjectMessage);
                Assert.AreEqual(expectedOutputString.ToString(), outputString);

                // Check if folder ResourcePackages is created
                Assert.IsTrue(Directory.Exists(expectedFolderPath));

                // Compare folders content
                var resourcePackageDefaultTemplateFolderPath = GetCachedResourcePackagePath(templatesVersion, this.GetDefaultResourcePackage(templatesVersion));
                var dir1Files = Directory.EnumerateFiles(resourcePackageDefaultTemplateFolderPath, "*", SearchOption.AllDirectories).Select(Path.GetFileName);
                var dir2Files = Directory.EnumerateFiles(expectedFolderPath, "*", SearchOption.AllDirectories).Select(Path.GetFileName);
                var diffs = dir1Files.Except(dir2Files);
                Assert.AreEqual(0, diffs.Count());
            }
        }

        [TestMethod]
        public void AddResourcePackageBasedOnCustomPackageTest()
        {
            var resourceName = "Test";
            var customPackageName = "CustomTestPackage";

            foreach (var templatesVersion in testedTemplateVersions)
            {
                var customPackagesFolderPath = Path.Combine(this.workingDirectory, Constants.TemplatesFolderName, templatesVersion, Constants.ResourcePackageTemplatesFolderName);
                var customPackagePath = Path.Combine(customPackagesFolderPath, customPackageName);
                Directory.CreateDirectory(Path.Combine(customPackagePath, "MVC", "Views", "Layouts"));
                File.WriteAllText(Path.Combine(customPackagePath, "MVC", "Views", "Layouts", "Custom.cshtml"), "<div>Custom</div>");

                try
                {
                    var process = ExecuteCommand(
                       commandName: Constants.AddResourcePackageCommandName,
                       resourceName: resourceName,
                       templatesVersion: templatesVersion,
                       templateName: customPackageName);

                    StreamReader myStreamReader = process.StandardOutput;
                    StreamWriter myStreamWriter = process.StandardInput;

                    // Answer to the prompt that says Sitefinity project is not recognized
                    myStreamWriter.WriteLine("y");
                    process.WaitForExit();

                    var expectedFolderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.ResourcePackagesFolderName, resourceName);
                    var outputString = myStreamReader.ReadToEnd();
                    var expectedOutputString = new StringBuilder();
                    expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);
                    expectedOutputString.AppendLine(string.Format(Constants.ResourcePackageCreatedMessage, resourceName, expectedFolderPath));
                    expectedOutputString.AppendLine(Constants.AddFilesToProjectMessage);
                    Assert.AreEqual(expectedOutputString.ToString(), outputString);

                    var copiedFiles = Directory.EnumerateFiles(expectedFolderPath, "*", SearchOption.AllDirectories)
                        .Select(path => Path.GetRelativePath(expectedFolderPath, path))
                        .ToList();
                    CollectionAssert.AreEqual(new[] { Path.Combine("MVC", "Views", "Layouts", "Custom.cshtml") }, copiedFiles);
                }
                finally
                {
                    Directory.Delete(customPackagesFolderPath, true);
                }
            }
        }

        [TestMethod]
        public void AddPageTemplateTest()
        {
            foreach (var templatesVersion in testedTemplateVersions)
            {
                this.AddResourceToResourcePackage(Constants.AddPageTemplateCommandName, Constants.DefaultSourceTemplateName, Constants.RazorFileExtension, Constants.PageTemplatesPath, templatesVersion);
            }
        }

        [TestMethod]
        public void AddGridWidgetTest()
        {
            foreach (var templatesVersion in testedTemplateVersions)
            {
                this.AddResourceToResourcePackage(Constants.AddGridWidgetCommandName, Constants.DefaultGridWidgetName, Constants.HtmlFileExtension, Constants.GridWidgetPath, templatesVersion);
            }
        }

        [TestMethod]
        public void AddWidgetTest()
        {
            var resourceName = "Test";

            foreach (var templatesVersion in testedTemplateVersions)
            {
                // first create mvc folder
                var mvcFolderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.MVCFolderName);
                Directory.CreateDirectory(mvcFolderPath);

                var process = ExecuteCommand(
                    commandName: Constants.AddCustomWidgetCommandName,
                    resourceName: resourceName,
                    templatesVersion: templatesVersion,
                    templateName: Constants.DefaultSourceTemplateName);

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                // Answer to the prompt that says Sitefinity project is not recognized
                myStreamWriter.WriteLine("y");
                process.WaitForExit();

                // Check output string to verify message
                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();
                expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);

                // assert controller
                var fileName = string.Format("{0}{1}{2}", resourceName, "Controller", Constants.CSharpFileExtension);
                var folderPath = Path.Combine(mvcFolderPath, Constants.ControllersFolderName);
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                // assert model
                fileName = string.Format("{0}{1}{2}", resourceName, "Model", Constants.CSharpFileExtension);
                folderPath = Path.Combine(mvcFolderPath, Constants.ModelsFolderName);
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                // assert view
                fileName = string.Format("{0}{1}", "Index", Constants.RazorFileExtension);
                folderPath = Path.Combine(mvcFolderPath, Constants.ViewsFolderName, resourceName);
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                if (Version.Parse(templatesVersion) < Version.Parse("12.2"))
                {
                    // assert designer
                    fileName = string.Format("{0}{1}", "designerview-simple", Constants.JavaScriptFileExtension);
                    folderPath = Path.Combine(mvcFolderPath, Constants.ScriptsFolderName, resourceName);
                    AssertFileCreated(folderPath, fileName, expectedOutputString);

                    // assert designer view
                    fileName = string.Format("{0}{1}", "DesignerView.Simple", Constants.RazorFileExtension);
                    folderPath = Path.Combine(mvcFolderPath, Constants.ViewsFolderName, resourceName);
                    AssertFileCreated(folderPath, fileName, expectedOutputString);
                }

                expectedOutputString.AppendLine(Constants.FilesAddedToProjectMessage);
                expectedOutputString.AppendLine(string.Format(Constants.CustomWidgetCreatedMessage, resourceName));
                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        public void AddResourcePackageWithSameNameTest()
        {
            var resourceName = "Test";

            foreach (var templatesVersion in testedTemplateVersions)
            {
                // first we create a resource package
                AddResource(Constants.AddResourcePackageCommandName, resourceName, templatesVersion, this.GetDefaultResourcePackage(templatesVersion));

                var process = ExecuteCommand(
                    commandName: Constants.AddResourcePackageCommandName,
                    resourceName: resourceName,
                    templatesVersion: templatesVersion,
                    templateName: this.GetDefaultResourcePackage(templatesVersion));

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                // Answer to the prompt that says Sitefinity project is not recognized
                myStreamWriter.WriteLine("y");
                process.WaitForExit();

                // Check output string to verify error is thrown
                var expectedFolderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.ResourcePackagesFolderName, resourceName);
                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();
                expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);
                expectedOutputString.AppendLine(string.Format(Constants.ResourceExistsMessage, Constants.AddResourcePackageCommandFullName, resourceName, expectedFolderPath));
                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        public void AddPageTemplateWithSameNameTest()
        {
            var resourceName = "Test";
            var resourcePackageName = "TestResourcePackage";

            foreach (var templatesVersion in testedTemplateVersions)
            {
                // first we create a resource package
                AddResource(Constants.AddResourcePackageCommandName, resourcePackageName, templatesVersion, this.GetDefaultResourcePackage(templatesVersion));

                // then a page template
                AddResource(Constants.AddPageTemplateCommandName, resourceName, templatesVersion, Constants.DefaultSourceTemplateName, resourcePackageName);

                var process = ExecuteCommand(
                    commandName: Constants.AddPageTemplateCommandName,
                    resourceName: resourceName,
                    templatesVersion: templatesVersion,
                    templateName: Constants.DefaultSourceTemplateName,
                    resourcePackageName: resourcePackageName);

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                // Answer to the prompt that says Sitefinity project is not recognized
                myStreamWriter.WriteLine("y");
                process.WaitForExit();

                // Check output string to verify message
                var fileName = string.Format("{0}{1}", resourceName, Constants.RazorFileExtension);
                var folderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.ResourcePackagesFolderName, resourcePackageName, Constants.PageTemplatesPath, fileName);
                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();
                expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);
                expectedOutputString.AppendLine(string.Format(Constants.FileExistsMessage, fileName, folderPath));
                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        public void AddGridWidgetWithSameNameTest()
        {
            var resourceName = "Test";
            var resourcePackageName = "TestResourcePackage";

            foreach (var templatesVersion in testedTemplateVersions)
            {
                // first we create a resource package
                AddResource(Constants.AddResourcePackageCommandName, resourcePackageName, templatesVersion, this.GetDefaultResourcePackage(templatesVersion));

                // then a grid template
                AddResource(Constants.AddGridWidgetCommandName, resourceName, templatesVersion, Constants.DefaultGridWidgetName, resourcePackageName);

                var process = ExecuteCommand(
                    commandName: Constants.AddGridWidgetCommandName,
                    resourceName: resourceName,
                    templatesVersion: templatesVersion,
                    templateName: Constants.DefaultGridWidgetName,
                    resourcePackageName: resourcePackageName);

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                // Answer to the prompt that says Sitefinity project is not recognized
                myStreamWriter.WriteLine("y");
                process.WaitForExit();

                // Check output string to verify message
                var fileName = string.Format("{0}{1}", resourceName, Constants.HtmlFileExtension);
                var folderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.ResourcePackagesFolderName, resourcePackageName, Constants.GridWidgetPath, fileName);
                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();
                expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);
                expectedOutputString.AppendLine(string.Format(Constants.FileExistsMessage, fileName, folderPath));
                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        public void AddWidgetWithSameNameTest()
        {
            var resourceName = "Test";

            foreach (var templatesVersion in testedTemplateVersions)
            {
                // first create mvc folder
                var mvcFolderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.MVCFolderName);
                Directory.CreateDirectory(mvcFolderPath);

                // then a widget
                AddResource(Constants.AddCustomWidgetCommandName, resourceName, templatesVersion, Constants.DefaultSourceTemplateName);

                var process = ExecuteCommand(
                    commandName: Constants.AddCustomWidgetCommandName,
                    resourceName: resourceName,
                    templatesVersion: templatesVersion,
                    templateName: Constants.DefaultSourceTemplateName);

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                // Answer to the prompt that says Sitefinity project is not recognized
                myStreamWriter.WriteLine("y");
                process.WaitForExit();

                // Check output string to verify message
                var fileName = string.Format("{0}{1}{2}", resourceName, "Controller", Constants.CSharpFileExtension);
                var folderPath = Path.Combine(mvcFolderPath, Constants.ControllersFolderName, fileName);
                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();
                expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);
                expectedOutputString.AppendLine(string.Format(Constants.FileExistsMessage, fileName, folderPath));
                expectedOutputString.AppendLine(string.Format(Constants.ErrorOccuredWhileCreatingItemFromTemplate, folderPath));

                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        public void AddResourcePackageNonExistingTemplateTest()
        {
            foreach (var templatesVersion in testedTemplateVersions)
            {
                this.AddResourceNonExistingTemplate(
                Constants.AddResourcePackageCommandName,
                Constants.AddResourcePackageCommandFullName,
                Constants.ResourcePackageTemplatesFolderName,
                templatesVersion,
                false,
                false);
            }
        }

        [TestMethod]
        public void AddResourcePackageInvalidTemplateNameTest()
        {
            var templatesVersion = this.testedTemplateVersions.Last();
            var templateName = @"..\..\Templates";

            var process = ExecuteCommand(
                commandName: Constants.AddResourcePackageCommandName,
                resourceName: "Test",
                templatesVersion: templatesVersion,
                templateName: templateName);

            process.StandardInput.WriteLine("y");
            process.WaitForExit();

            var expectedOutputString = new StringBuilder();
            expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);
            expectedOutputString.AppendLine(string.Format(Constants.InvalidTemplateNameMessage, templateName));

            Assert.AreEqual(expectedOutputString.ToString(), process.StandardOutput.ReadToEnd());
            Assert.IsFalse(Directory.Exists(Path.Combine(this.testFolderPaths[templatesVersion], Constants.ResourcePackagesFolderName, "Test")));
        }

        [TestMethod]
        public void AddGridWidgetNonExistingTemplateTest()
        {
            foreach (var templatesVersion in testedTemplateVersions)
            {
                this.AddResourceNonExistingTemplate(
                Constants.AddGridWidgetCommandName,
                Constants.AddGridWidgetCommandFullName,
                Constants.GridWidgetTemplatesFolderName,
                templatesVersion,
                true,
                true);
            }
        }

        [TestMethod]
        public void AddPageTemplateNonExistingTemplateTest()
        {
            foreach (var templatesVersion in testedTemplateVersions)
            {
                this.AddResourceNonExistingTemplate(
                Constants.AddPageTemplateCommandName,
                Constants.AddPageTemplateCommandFullName,
                Constants.PageTemplateTemplatesFolderName,
                templatesVersion,
                true,
                true);
            }
        }

        [TestMethod]
        public void AddWidgetNonExistingTemplateTest()
        {
            foreach (var templatesVersion in testedTemplateVersions)
            {
                // first create mvc folder
                var mvcFolderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.MVCFolderName);
                Directory.CreateDirectory(mvcFolderPath);

                this.AddResourceNonExistingTemplate(
                Constants.AddCustomWidgetCommandName,
                Constants.AddCustomWidgetCommandFullName,
                Constants.CustomWidgetTemplatesFolderName,
                templatesVersion,
                false,
                false);
            }
        }

        [TestMethod]
        public void AddPageTemplateNonExistingResourcePackageTest()
        {
            foreach (var templatesVersion in testedTemplateVersions)
            {
                this.AddResourceNonExistingResourcePackage(Constants.AddPageTemplateCommandName, Constants.DefaultSourceTemplateName, Constants.PageTemplatesPath, templatesVersion);
            }
        }

        [TestMethod]
        public void AddGridWidgetNonExistingResourcePackageTest()
        {
            foreach (var templatesVersion in testedTemplateVersions)
            {
                this.AddResourceNonExistingResourcePackage(Constants.AddGridWidgetCommandName, Constants.DefaultGridWidgetName, Constants.GridWidgetPath, templatesVersion);
            }
        }

        [TestMethod]
        public void AddWidgetNonExistingMVCFolderTest()
        {
            var resourceName = "Test";

            foreach (var templatesVersion in testedTemplateVersions)
            {
                var process = ExecuteCommand(
                commandName: Constants.AddCustomWidgetCommandName,
                resourceName: resourceName,
                templatesVersion: templatesVersion,
                templateName: Constants.DefaultSourceTemplateName);

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                // Answer to the prompt that says Sitefinity project is not recognized
                myStreamWriter.WriteLine("y");
                process.WaitForExit();

                // Check output string to verify message
                var folderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.MVCFolderName);
                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();
                expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);
                expectedOutputString.AppendLine(string.Format(Constants.DirectoryNotFoundMessage, folderPath));
                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        public void VerifyMessageForSupportedVersionTest()
        {
            var resourceName = "Test";

            var process = ExecuteCommand(
            commandName: Constants.AddResourcePackageCommandName,
            resourceName: resourceName,
            templateName: Constants.DefaultResourcePackageName);

            StreamReader myStreamReader = process.StandardOutput;
            StreamWriter myStreamWriter = process.StandardInput;

            // Answer to the prompt that says Sitefinity project is not recognized
            myStreamWriter.WriteLine("y");
            process.WaitForExit();

            // Check output string to verify message
            var expectedFolderPath = Path.Combine(this.testFolderPaths[this.GetLatestTemplatesVersion()], Constants.ResourcePackagesFolderName, resourceName);
            var outputString = myStreamReader.ReadToEnd();
            var expectedOutputString = new StringBuilder();
            expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);
            expectedOutputString.AppendLine(string.Format(Constants.ProducedFilesVersionMessage, this.GetLatestTemplatesVersion()));
            expectedOutputString.AppendLine(string.Format(Constants.ResourcePackageCreatedMessage, resourceName, expectedFolderPath));
            expectedOutputString.AppendLine(Constants.AddFilesToProjectMessage);
            Assert.AreEqual(expectedOutputString.ToString(), outputString);
        }

        [TestMethod]
        public void VerifyPromptsForTemplateNameAndResourcePackageNameTest()
        {
            var resourceName = "Test";
            var resourcePackageName = "TestResourcePackage";

            foreach (var templatesVersion in testedTemplateVersions)
            {
                // first we create a resource package
                AddResource(Constants.AddResourcePackageCommandName, resourcePackageName, templatesVersion, this.GetDefaultResourcePackage(templatesVersion));

                var process = ExecuteCommand(
                    commandName: Constants.AddGridWidgetCommandName,
                    resourceName: resourceName,
                    templatesVersion: templatesVersion);

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                // Answer to the prompt that says Sitefinity project is not recognized
                myStreamWriter.WriteLine("y");
                myStreamWriter.WriteLine("");
                myStreamWriter.WriteLine(resourcePackageName);
                process.WaitForExit();

                // Check output string to verify message
                var fileName = string.Format("{0}{1}", resourceName, Constants.HtmlFileExtension);
                var folderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.ResourcePackagesFolderName, resourcePackageName, Constants.GridWidgetPath);
                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();
                expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);
                var prompMessage = string.Format(Constants.SourceTemplatePromptMessage, Constants.AddGridWidgetCommandFullName);
                expectedOutputString.Append(string.Format("{0} [{1}] ", prompMessage, Constants.DefaultGridWidgetName));
                var expectedResourcePackageName = this.GetDefaultResourcePackage(templatesVersion);
                expectedOutputString.Append(string.Format("{0} [{1}] ", Constants.EnterResourcePackagePromptMessage, expectedResourcePackageName));

                AssertFileCreated(folderPath, fileName, expectedOutputString);

                expectedOutputString.AppendLine(Constants.AddFilesToProjectMessage);
                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        public void VerifyPromptsCustomTemplateTest()
        {
            var resourceName = "Test";
            var resourcePackageName = "TestResourcePackage";
            var templateName = "Test";

            foreach (var templatesVersion in testedTemplateVersions)
            {
                // first we create a resource package
                AddResource(Constants.AddResourcePackageCommandName, resourcePackageName, templatesVersion, this.GetDefaultResourcePackage(templatesVersion));

                var process = ExecuteCommand(
                    commandName: Constants.AddPageTemplateCommandName,
                    resourceName: resourceName,
                    templatesVersion: templatesVersion,
                    templateName: templateName,
                    resourcePackageName: resourcePackageName);

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                var expectedOutputString = new StringBuilder();
                expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);

                var inputString = new StringBuilder();

                // read config file
                var configTemplateFileName = string.Format("{0}.config.json", templateName);
                var configTemplateFilePath = Path.Combine(
                    this.workingDirectory,
                    Constants.TemplatesFolderName,
                    templatesVersion,
                    Constants.PageTemplateTemplatesFolderName,
                    configTemplateFileName);

                if (File.Exists(configTemplateFilePath))
                {
                    List<string> templateParams = new List<string>();
                    using (StreamReader reader = new StreamReader(configTemplateFilePath))
                    {
                        string content = reader.ReadToEnd();
                        templateParams = Newtonsoft.Json.JsonConvert.DeserializeObject<List<string>>(content);
                    }

                    foreach (var parameter in templateParams)
                    {
                        expectedOutputString.Append(string.Format("Please enter {0}: ", parameter));
                        inputString.AppendLine(Guid.NewGuid().ToString());
                    }
                }

                // Answer to the prompt that says Sitefinity project is not recognized
                myStreamWriter.WriteLine("y");

                // build answers
                myStreamWriter.Write(inputString.ToString());
                process.WaitForExit();

                // Check output string to verify message
                var fileName = string.Format("{0}{1}", resourceName, Constants.RazorFileExtension);
                var folderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.ResourcePackagesFolderName, resourcePackageName, Constants.PageTemplatesPath);
                var outputString = myStreamReader.ReadToEnd();

                AssertFileCreated(folderPath, fileName, expectedOutputString);
                expectedOutputString.AppendLine(Constants.AddFilesToProjectMessage);

                // assert file content
                var filePath = Path.Combine(folderPath, fileName);
                var generatedFileContent = File.ReadAllText(filePath);
                Assert.AreEqual(expectedOutputString.ToString(), outputString);

                var enteredPrompts = inputString.ToString().TrimEnd().Split(Environment.NewLine);
                Assert.IsTrue(enteredPrompts.All(s => generatedFileContent.Contains(s)));
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void AddModuleTest(bool useSln)
        {
            var resourceName = "Test";

            foreach (var templatesVersion in this.testedTemplateVersions)
            {
                var testFolderPath = this.testFolderPaths[templatesVersion];

                var moduleFolderPath = Path.Combine(this.testFolderPaths[templatesVersion], resourceName);

                this.testFolderPaths[templatesVersion] = this.CreateDummySolution(this.testFolderPaths[templatesVersion], useSln);
                Process process;
                try
                {
                    process = ExecuteCommand(
                                commandName: Constants.AddModuleCommandName,
                                resourceName: resourceName,
                                templatesVersion: templatesVersion,
                                templateName: Constants.DefaultSourceTemplateName);
                }
                finally
                {
                    this.testFolderPaths[templatesVersion] = testFolderPath;
                }

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                process.WaitForExit();

                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();

                var fileName = string.Format("{0}{1}", "AssemblyInfo", Constants.CSharpFileExtension);
                var folderPath = Path.Combine(moduleFolderPath, "Properties");
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                fileName = string.Format("{0}{1}", resourceName, Constants.CsprojFileExtension);
                folderPath = moduleFolderPath;
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                var sitefinityDllRelativePath = this.GetSolutionRelativePath(folderPath, "Telerik.Sitefinity.dll", useSln);
                var binFolderRelativePath = Path.GetDirectoryName(sitefinityDllRelativePath);
                var csProjContents = File.ReadAllText(Path.Combine(folderPath, fileName));

                var outputPathCount = this.CountStringOccurrences(csProjContents, $"<OutputPath>{binFolderRelativePath}</OutputPath>");

                Assert.AreEqual(2, outputPathCount);
                Assert.IsTrue(csProjContents.Contains($"<HintPath>{Path.Combine(sitefinityDllRelativePath)}</HintPath>"));

                fileName = string.Format("{0}{1}{2}", resourceName, "Module", Constants.CSharpFileExtension);
                folderPath = moduleFolderPath;
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                fileName = string.Format("{0}{1}{2}", resourceName, "Config", Constants.CSharpFileExtension);
                folderPath = moduleFolderPath;
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                if (Version.Parse(templatesVersion) < Version.Parse("12.0"))
                {
                    fileName = string.Format("{0}{1}{2}", resourceName, "Installer", Constants.CSharpFileExtension);
                    folderPath = moduleFolderPath;
                    AssertFileCreated(folderPath, fileName, expectedOutputString);
                }

                expectedOutputString.AppendLine(Constants.FilesAddedToProjectMessage);
                expectedOutputString.AppendLine(string.Format(Constants.ModuleCreatedMessage, resourceName));
                expectedOutputString.AppendLine(string.Format(Constants.AddFilesToSolutionSuccessMessage, $"{testFolderPath}\\{resourceName}\\{resourceName}{Constants.CsprojFileExtension}"));
                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void AddModuleWithSameNameTest(bool useSln)
        {
            var resourceName = "Test";

            foreach (var templatesVersion in this.testedTemplateVersions)
            {
                var testFolderPath = this.testFolderPaths[templatesVersion];

                var moduleFolderPath = Path.Combine(this.testFolderPaths[templatesVersion], resourceName);

                Directory.CreateDirectory(moduleFolderPath);

                var filePath = Path.Combine(moduleFolderPath, $"{resourceName}Module{Constants.CSharpFileExtension}");

                using (File.Create(filePath))
                {
                }

                this.testFolderPaths[templatesVersion] = this.CreateDummySolution(this.testFolderPaths[templatesVersion], useSln);
                Process process;
                try
                {
                    process = ExecuteCommand(
                                commandName: Constants.AddModuleCommandName,
                                resourceName: resourceName,
                                templatesVersion: templatesVersion,
                                templateName: Constants.DefaultSourceTemplateName);
                }
                finally
                {
                    this.testFolderPaths[templatesVersion] = testFolderPath;
                }

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                process.WaitForExit();

                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();

                expectedOutputString.AppendLine(string.Format(Constants.FileExistsMessage, Path.GetFileName(filePath), filePath));
                Assert.IsTrue(outputString.Contains(expectedOutputString.ToString()));
            }
        }

        [TestMethod]
        public void AddModuleNoProject()
        {
            var resourceName = "Test";

            foreach (var templatesVersion in this.testedTemplateVersions)
            {
                var process = ExecuteCommand(
                                    commandName: Constants.AddModuleCommandName,
                                    resourceName: resourceName,
                                    templatesVersion: templatesVersion,
                                    templateName: Constants.DefaultSourceTemplateName);


                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                process.WaitForExit();

                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();

                expectedOutputString.AppendLine(Constants.ProjectNotFound);
                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void AddModuleInvalidSolution(bool useSln)
        {
            var resourceName = "Test";

            foreach (var templatesVersion in this.testedTemplateVersions)
            {
                var testFolderPath = this.testFolderPaths[templatesVersion];

                this.testFolderPaths[templatesVersion] = this.CreateDummySolution(this.testFolderPaths[templatesVersion], useSln, false);

                Process process;
                try
                {
                    process = ExecuteCommand(
                                commandName: Constants.AddModuleCommandName,
                                resourceName: resourceName,
                                templatesVersion: templatesVersion,
                                templateName: Constants.DefaultSourceTemplateName);
                }
                finally
                {
                    this.testFolderPaths[templatesVersion] = testFolderPath;
                }

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                process.WaitForExit();

                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();

                if (useSln)
                {
                    expectedOutputString.AppendLine(Constants.SolutionNotReadable);
                }

                Assert.IsTrue(outputString.Contains(expectedOutputString.ToString()));
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void AddTestsTest(bool useSln)
        {
            var resourceName = "Test";

            foreach (var templatesVersion in this.testedTemplateVersions)
            {
                var testFolderPath = this.testFolderPaths[templatesVersion];

                var testsFolderPath = Path.Combine(this.testFolderPaths[templatesVersion], resourceName);

                this.testFolderPaths[templatesVersion] = this.CreateDummySolution(this.testFolderPaths[templatesVersion], useSln);
                Process process;
                try
                {
                    process = ExecuteCommand(
                                commandName: Constants.AddIntegrationTestsCommandName,
                                resourceName: resourceName,
                                templatesVersion: templatesVersion,
                                templateName: Constants.DefaultSourceTemplateName);
                }
                finally
                {
                    this.testFolderPaths[templatesVersion] = testFolderPath;
                }

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                process.WaitForExit();

                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();

                var fileName = string.Format("{0}{1}", "AssemblyInfo", Constants.CSharpFileExtension);
                var folderPath = Path.Combine(testsFolderPath, "Properties");
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                fileName = string.Format("{0}{1}", resourceName, Constants.CsprojFileExtension);
                folderPath = testsFolderPath;
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                var sitefinityDllRelativePath = this.GetSolutionRelativePath(folderPath, "Telerik.Sitefinity.dll", useSln);
                var binFolderRelativePath = Path.GetDirectoryName(sitefinityDllRelativePath);
                var csProjContents = File.ReadAllText(Path.Combine(folderPath, fileName));

                var outputPathCount = this.CountStringOccurrences(csProjContents, $"<OutputPath>{binFolderRelativePath}</OutputPath>");

                Assert.AreEqual(2, outputPathCount);

                fileName = string.Format("{0}{1}", "DemoTests", Constants.CSharpFileExtension);
                folderPath = testsFolderPath;
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                fileName = string.Format("{0}{1}", Constants.PackagesFileName, Constants.ConfigFileExtension);
                folderPath = testsFolderPath;
                AssertFileCreated(folderPath, fileName, expectedOutputString);

                // after 14.3 we change the structure of int tests project
                if (Version.Parse(templatesVersion) < Version.Parse("14.3"))
                {
                    fileName = string.Format("{0}{1}", "TestAuthors", Constants.CSharpFileExtension);
                    folderPath = testsFolderPath;
                    AssertFileCreated(folderPath, fileName, expectedOutputString);

                    fileName = string.Format("{0}{1}", "TestCategories", Constants.CSharpFileExtension);
                    folderPath = testsFolderPath;
                    AssertFileCreated(folderPath, fileName, expectedOutputString);
                }
                else
                {
                    fileName = string.Format("{0}{1}", "IntegrationTestsSettings", Constants.JsonFileExtension);
                    folderPath = testsFolderPath;
                    AssertFileCreated(folderPath, fileName, expectedOutputString);
                }

                expectedOutputString.AppendLine(Constants.FilesAddedToProjectMessage);
                expectedOutputString.AppendLine(string.Format(Constants.IntegrationTestsCreatedMessage, resourceName));
                expectedOutputString.AppendLine(string.Format(Constants.AddFilesToSolutionSuccessMessage, $"{testFolderPath}\\{resourceName}\\{resourceName}{Constants.CsprojFileExtension}"));
                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void AddTestsWithSameNameTest(bool useSln)
        {
            var resourceName = "Test";

            foreach (var templatesVersion in this.testedTemplateVersions)
            {
                var testFolderPath = this.testFolderPaths[templatesVersion];

                var testsFolderPath = Path.Combine(this.testFolderPaths[templatesVersion], resourceName);

                Directory.CreateDirectory(testsFolderPath);

                var filePath = Path.Combine(testsFolderPath, $"DemoTests{Constants.CSharpFileExtension}");

                using (File.Create(filePath))
                {
                }

                this.testFolderPaths[templatesVersion] = this.CreateDummySolution(this.testFolderPaths[templatesVersion], useSln);
                Process process;
                try
                {
                    process = ExecuteCommand(
                                commandName: Constants.AddIntegrationTestsCommandName,
                                resourceName: resourceName,
                                templatesVersion: templatesVersion,
                                templateName: Constants.DefaultSourceTemplateName);
                }
                finally
                {
                    this.testFolderPaths[templatesVersion] = testFolderPath;
                }

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                process.WaitForExit();

                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();

                expectedOutputString.AppendLine(string.Format(Constants.FileExistsMessage, Path.GetFileName(filePath), filePath));
                Assert.IsTrue(outputString.Contains(expectedOutputString.ToString()));
            }
        }

        [TestMethod]
        public void AddTestsNoProject()
        {
            var resourceName = "Test";

            foreach (var templatesVersion in this.testedTemplateVersions)
            {

                var process = ExecuteCommand(
                                    commandName: Constants.AddIntegrationTestsCommandName,
                                    resourceName: resourceName,
                                    templatesVersion: templatesVersion,
                                    templateName: Constants.DefaultSourceTemplateName);


                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                process.WaitForExit();

                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();

                expectedOutputString.AppendLine(Constants.ProjectNotFound);
                Assert.AreEqual(expectedOutputString.ToString(), outputString);
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void AddTestsInvalidSolution(bool useSln)
        {
            var resourceName = "Test";
            foreach (var templatesVersion in this.testedTemplateVersions)
            {
                var testFolderPath = this.testFolderPaths[templatesVersion];

                this.testFolderPaths[templatesVersion] = this.CreateDummySolution(this.testFolderPaths[templatesVersion], useSln, false);

                Process process;
                try
                {
                    process = ExecuteCommand(
                                commandName: Constants.AddIntegrationTestsCommandName,
                                resourceName: resourceName,
                                templatesVersion: templatesVersion,
                                templateName: Constants.DefaultSourceTemplateName);

                }
                finally
                {
                    this.testFolderPaths[templatesVersion] = testFolderPath;
                }

                StreamReader myStreamReader = process.StandardOutput;
                StreamWriter myStreamWriter = process.StandardInput;

                process.WaitForExit();

                var outputString = myStreamReader.ReadToEnd();
                var expectedOutputString = new StringBuilder();

                if (useSln)
                {
                    expectedOutputString.AppendLine(Constants.SolutionNotReadable);
                }

                Assert.IsTrue(outputString.Contains(expectedOutputString.ToString()));
            }
        }

        private string CreateDummySolution(string folderPath, bool useSln, bool valid = true)
        {
            string extension = useSln ? Constants.SlnFileExtension : Constants.SlnxFileExtension;
            string templateType = useSln ? "Sln" : "Slnx";
            var solutionPath = Path.Combine(folderPath, $"Test{extension}");
            string solutionContents;

            if (valid)
            {
                solutionContents = File.ReadAllText($"{Directory.GetCurrentDirectory()}\\SolutionFileEditorTests\\Data\\WithElements{templateType}.template");
            }
            else
            {
                solutionContents = File.ReadAllText($"{Directory.GetCurrentDirectory()}\\SolutionFileEditorTests\\Data\\WithoutElements{templateType}.template");
            }

            File.WriteAllText(solutionPath, solutionContents);

            var webAppFolderPath = Path.Combine(folderPath, "SitefinityWebApp");
            Directory.CreateDirectory(webAppFolderPath);

            var webAppProjPath = Path.Combine(webAppFolderPath, "SitefinityWebApp.csproj");
            var webAppProjContents = File.ReadAllText($"{Directory.GetCurrentDirectory()}\\CsProjectFileEditorTests\\Data\\WithElements.csproj");
            File.WriteAllText(webAppProjPath, webAppProjContents);

            var binaryFolderPath = Path.Combine(webAppFolderPath, "bin");
            Directory.CreateDirectory(binaryFolderPath);

            var binaryFilesPath = Path.Combine(binaryFolderPath, "Telerik.Sitefinity.dll");
            using (File.Create(binaryFilesPath))
            {
            }

            return webAppFolderPath;
        }

        private string GetDefaultResourcePackage(string version)
        {
            CultureInfo cultureInfo = (CultureInfo)CultureInfo.CurrentCulture.Clone();
            cultureInfo.NumberFormat.NumberDecimalSeparator = ".";
            var versionValue = float.Parse(version, cultureInfo.NumberFormat);
            if (versionValue < 14.1)
            {
                return Constants.DefaultResourcePackageName_VersionsBefore14_1;
            }
            else
            {
                return Constants.DefaultResourcePackageName;
            }
        }

        private void AddResourceToResourcePackage(string commandName, string defaultTemplateName, string fileExtension, string templatePath, string templatesVersion)
        {
            var resourceName = "Test";
            var resourcePackageName = "TestResourcePackage";

            // first we create a resource package
            AddResource(Constants.AddResourcePackageCommandName, resourcePackageName, templatesVersion, this.GetDefaultResourcePackage(templatesVersion));

            var process = ExecuteCommand(
                commandName: commandName,
                resourceName: resourceName,
                templatesVersion: templatesVersion,
                resourcePackageName: resourcePackageName,
                templateName: defaultTemplateName);

            StreamReader myStreamReader = process.StandardOutput;
            StreamWriter myStreamWriter = process.StandardInput;

            // Answer to the prompt that says Sitefinity project is not recognized
            myStreamWriter.WriteLine("y");
            process.WaitForExit();

            // Check output string to verify message
            var fileName = string.Format("{0}{1}", resourceName, fileExtension);
            var folderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.ResourcePackagesFolderName, resourcePackageName, templatePath);
            var outputString = myStreamReader.ReadToEnd();
            var expectedOutputString = new StringBuilder();
            expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);

            AssertFileCreated(folderPath, fileName, expectedOutputString);

            expectedOutputString.AppendLine(Constants.AddFilesToProjectMessage);
            Assert.AreEqual(expectedOutputString.ToString(), outputString);
        }

        private void AddResourceNonExistingTemplate(string commandName, string commandFullName, string resourceTemplatesFolderName, string templatesVersion, bool templateIsFile = false, bool createResourcePackage = false)
        {
            var resourceName = "Test";
            var templateName = "NonExistingTemplate";
            string resourcePackageName = null;

            if (createResourcePackage)
            {
                resourcePackageName = "TestResourcePackage";
                AddResource(Constants.AddResourcePackageCommandName, resourcePackageName, templatesVersion, this.GetDefaultResourcePackage(templatesVersion));
            }

            var process = ExecuteCommand(
                commandName: commandName,
                resourceName: resourceName,
                templatesVersion: templatesVersion,
                templateName: templateName,
                resourcePackageName: resourcePackageName);

            StreamReader myStreamReader = process.StandardOutput;
            StreamWriter myStreamWriter = process.StandardInput;

            // Answer to the prompt that says Sitefinity project is not recognized
            myStreamWriter.WriteLine("y");
            process.WaitForExit();

            // Check output string to verify message
            var templatePath = templateName;
            if (templateIsFile)
            {
                templatePath = string.Format("{0}.Template", templateName);
            }

            var expectedFolderPath = Path.Combine(this.workingDirectory, Constants.TemplatesFolderName, templatesVersion, resourceTemplatesFolderName, templatePath);
            var outputString = myStreamReader.ReadToEnd();
            var expectedOutputString = new StringBuilder();
            expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);

            if (commandName == Constants.AddResourcePackageCommandName)
            {
                expectedFolderPath = GetCachedResourcePackagePath(templatesVersion, templateName);
            }

            expectedOutputString.AppendLine(string.Format(Constants.TemplateNotFoundMessage, commandFullName, expectedFolderPath));

            if (commandName == Constants.AddResourcePackageCommandName)
            {
                var availablePackages = Directory.GetDirectories(Path.GetDirectoryName(expectedFolderPath))
                    .Select(Path.GetFileName)
                    .Where(name => !name.StartsWith('.'))
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase);

                expectedOutputString.AppendLine(string.Format(Constants.AvailableResourcePackagesMessage, string.Join(", ", availablePackages)));
            }

            Assert.AreEqual(expectedOutputString.ToString(), outputString);
        }

        private void AddResourceNonExistingResourcePackage(string commandName, string templateName, string destinationPath, string templatesVersion)
        {
            var resourceName = "Test";
            var resourcePackageName = "TestResourcePackage";

            var process = ExecuteCommand(
                commandName: commandName,
                resourceName: resourceName,
                templatesVersion: templatesVersion,
                resourcePackageName: resourcePackageName,
                templateName: templateName);

            StreamReader myStreamReader = process.StandardOutput;
            StreamWriter myStreamWriter = process.StandardInput;


            // Answer to the prompt that says Sitefinity project is not recognized
            myStreamWriter.WriteLine("y");
            process.WaitForExit();

            // Check output string to verify message
            var folderPath = Path.Combine(this.testFolderPaths[templatesVersion], Constants.ResourcePackagesFolderName, resourcePackageName, destinationPath);
            var outputString = myStreamReader.ReadToEnd();
            var expectedOutputString = new StringBuilder();
            expectedOutputString.AppendFormat("{0} [y/N] ", Constants.SitefinityNotRecognizedMessage);
            expectedOutputString.AppendLine(string.Format(Constants.DirectoryNotFoundMessage, folderPath));
            Assert.AreEqual(expectedOutputString.ToString(), outputString);
        }

        private static string AddOptionToArguments(string args, string optionName, string optionValue)
        {
            return string.Format("{0} {1} \"{2}\"", args, optionName, optionValue);
        }

        private static string GetWorkingDirectory()
        {
            var solutionRootPath = Directory.GetParent(Directory.GetCurrentDirectory()).Parent.Parent.Parent.Parent.FullName;
            return Path.Combine(solutionRootPath, "Sitefinity CLI", "bin", "net9.0", "win-x64");
        }

        private static string GetCachedResourcePackagePath(string templatesVersion, string packageName)
        {
            var tagFolder = Directory.GetDirectories(ResourcePackagesCachePath, $"{Constants.ResourcePackagesTagPrefix}{templatesVersion}.*")
                .Select(path => new { Path = path, Version = Version.Parse(Path.GetFileName(path).Substring(Constants.ResourcePackagesTagPrefix.Length)) })
                .OrderByDescending(x => x.Version)
                .First();

            return Path.Combine(tagFolder.Path, packageName);
        }

        private static Process CreateNewProcess(string workingDirectory)
        {
            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WorkingDirectory = workingDirectory
                }
            };

            process.StartInfo.Environment[Constants.ResourcePackagesCacheEnvironmentVariable] = ResourcePackagesCachePath;

            return process;
        }

        private Process CreateNewProcess()
        {
            return CreateNewProcess(this.workingDirectory);
        }

        private Process ExecuteCommand(string commandName, string resourceName, string templatesVersion = null, string templateName = null, string resourcePackageName = null, string description = null)
        {
            var process = this.CreateNewProcess();

            var args = string.Format("/C dotnet sf.dll {0} {1} \"{2}\"", Constants.AddCommandName, commandName, resourceName);
            args = AddOptionToArguments(args, "-r", templatesVersion != null ? this.testFolderPaths[templatesVersion] : this.testFolderPaths[this.GetLatestTemplatesVersion()]);

            if (templateName != null)
            {
                args = AddOptionToArguments(args, "-t", templateName);
            }

            if (templatesVersion != null)
            {
                args = AddOptionToArguments(args, "-v", templatesVersion);
            }

            if (resourcePackageName != null)
            {
                args = AddOptionToArguments(args, "-p", resourcePackageName);
            }

            if (description != null)
            {
                args = AddOptionToArguments(args, "-d", description);
            }

            process.StartInfo.Arguments = args;
            process.Start();

            return process;
        }

        private void AddResource(string commandName, string resourceName, string templatesVersion, string templateName, string resourcePackageName = null)
        {
            var process = this.ExecuteCommand(
                commandName: commandName,
                resourceName: resourceName,
                templatesVersion: templatesVersion,
                templateName: templateName,
                resourcePackageName: resourcePackageName);

            StreamWriter myStreamWriter = process.StandardInput;

            // Answer to the prompt that says Sitefinity project is not recognized
            myStreamWriter.WriteLine("y");
            process.WaitForExit();
        }

        private static void AssertFileCreated(string folderPath, string fileName, StringBuilder builder)
        {
            var filePath = Path.Combine(folderPath, fileName);
            builder.AppendLine(string.Format(Constants.FileCreatedMessage, fileName, filePath));
            Assert.IsTrue(File.Exists(filePath), filePath);
        }

        private string GetLatestTemplatesVersion()
        {
            CultureInfo cultureInfo = (CultureInfo)CultureInfo.CurrentCulture.Clone();
            var versions = this.GetAllTemplatesVersions(cultureInfo);

            versions.Sort();
            return versions.Last().ToString("n1", cultureInfo);
        }

        private List<float> GetAllTemplatesVersions(CultureInfo cultureInfo)
        {
            var templatesFolderPath = Path.Combine(this.workingDirectory, Constants.TemplatesFolderName);
            var directoryNames = Directory.GetDirectories(templatesFolderPath);
            List<float> versions = new List<float>();
            cultureInfo.NumberFormat.NumberDecimalSeparator = ".";
            foreach (var name in directoryNames)
            {
                float version;
                if (float.TryParse(Path.GetFileName(name), NumberStyles.Any, cultureInfo, out version))
                {
                    versions.Add(version);
                }
            }

            return versions;
        }

        private string GetSolutionRelativePath(string relativeTo, string fileName, bool useSln)
        {
            var currentPath = relativeTo;
            string extension = useSln ? Constants.SlnFileExtension : Constants.SlnxFileExtension;
            while (Directory.EnumerateFiles(currentPath, @$"*{extension}", SearchOption.TopDirectoryOnly).FirstOrDefault() == null)
            {
                currentPath = Directory.GetParent(currentPath)?.ToString();
            }

            if (string.IsNullOrEmpty(currentPath))
            {
                throw new FileNotFoundException("Unable to find sln file");
            }

            var path = Directory.EnumerateFiles(currentPath, fileName, SearchOption.AllDirectories).FirstOrDefault();

            if (string.IsNullOrEmpty(path))
            {
                throw new FileNotFoundException($"Unable to find {fileName}");
            }

            return Path.GetRelativePath(relativeTo, path);
        }

        private int CountStringOccurrences(string text, string pattern)
        {
            // Loop through all instances of the string 'text'.
            int count = 0;
            int i = 0;
            while ((i = text.IndexOf(pattern, i)) != -1)
            {
                i += pattern.Length;
                count++;
            }
            return count;
        }
    }
}
