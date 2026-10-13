using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MyHoster.Services
{
    /// <summary>Build/publish steps, ported from the old <c>HostMaker</c> and made stateless.</summary>
    public class HostPublisher : IHostPublisher
    {
        private readonly HostingOptions _options;
        private readonly IProjectInspector _projectInspector;

        public HostPublisher(HostingOptions options, IProjectInspector projectInspector)
        {
            _options = options;
            _projectInspector = projectInspector;
        }

        /// <summary>Ensures the port's host folder exists and is empty (clean publish target).</summary>
        public void PrepareHost(int port)
        {
            string path = _options.GetHostPath(port);
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            Directory.CreateDirectory(path);
        }

        /// <summary>Copies the selected UI source into the project's wwwroot, excluding configured folders.</summary>
        public void CopyUi(int port, string uiSourceDirectory, string projectDirectory)
        {
            if (string.IsNullOrWhiteSpace(projectDirectory))
                throw new InvalidOperationException("Project directory is not set.");
            if (string.IsNullOrWhiteSpace(uiSourceDirectory))
                throw new InvalidOperationException("UI source directory is not set.");

            string dest = Path.Combine(projectDirectory, _options.ProjectWwwrootDirectory);
            CopyDirectory(uiSourceDirectory, dest, overwrite: true, excludeDirectoryNames: _options.UiCopyExcludes);
        }

        /// <summary>Publishes the selected project into the port's host folder.</summary>
        public void PublishProject(int port, string projectDirectory)
        {
            if (string.IsNullOrWhiteSpace(projectDirectory))
                throw new InvalidOperationException("Project directory is not set.");

            // The project file is the single .csproj in the folder (throws if none or more than one).
            string projectPath = _projectInspector.FindProjectFile(projectDirectory);
            string outputDir = _options.GetHostPath(port);

            var psi = new ProcessStartInfo("dotnet", $"publish \"{projectPath}\" -o \"{outputDir}\" --configuration Release")
            {
                WorkingDirectory = projectDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start 'dotnet publish'.");

            // Read stdout asynchronously while draining stderr to avoid a full-buffer deadlock.
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            string stdout = stdoutTask.GetAwaiter().GetResult();

            if (process.ExitCode != 0)
                throw new Exception($"Publish failed with exit code {process.ExitCode}.\n{stderr}\n{stdout}".Trim());
        }

        /// <summary>Writes a fresh ApplicationServiceBrokerId into the published development appsettings.</summary>
        public void ChangeAppId(int port)
        {
            string hostPath = _options.GetHostPath(port);
            string appSettingsPath = Path.Combine(hostPath, _options.AppSettingsDevelopmentFileName);
            if (!File.Exists(appSettingsPath))
                throw new FileNotFoundException($"App settings file not found: {appSettingsPath}");

            JObject root = JObject.Parse(File.ReadAllText(appSettingsPath));
            if (root["ServiceBrokerOptions"] is not JObject serviceBrokerOptions)
            {
                serviceBrokerOptions = new JObject();
                root["ServiceBrokerOptions"] = serviceBrokerOptions;
            }

            serviceBrokerOptions["ApplicationServiceBrokerId"] = Guid.NewGuid().ToString();
            File.WriteAllText(appSettingsPath, JsonConvert.SerializeObject(root, Formatting.Indented));
        }

        private static void CopyDirectory(string sourceDir, string destDir, bool overwrite, string[] excludeDirectoryNames)
        {
            if (!Directory.Exists(sourceDir))
                throw new DirectoryNotFoundException($"Source UI directory not found: {sourceDir}");
            if (!Directory.Exists(destDir))
                Directory.CreateDirectory(destDir);

            foreach (string filePath in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                string relativePath = Path.GetRelativePath(sourceDir, filePath);

                if (excludeDirectoryNames is { Length: > 0 })
                {
                    string[] segments = relativePath.Split(Path.DirectorySeparatorChar);
                    if (segments.Any(s => excludeDirectoryNames.Contains(s)))
                        continue;
                }

                string destFilePath = Path.Combine(destDir, relativePath);
                string? destFileDir = Path.GetDirectoryName(destFilePath);
                if (destFileDir != null && !Directory.Exists(destFileDir))
                    Directory.CreateDirectory(destFileDir);

                File.Copy(filePath, destFilePath, overwrite);
            }
        }
    }
}
