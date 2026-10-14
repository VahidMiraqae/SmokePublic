using System;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AShort.Hoster.Services
{
    public class HostPublisher : IHostPublisher
    {
        private readonly HostingOptions _options;
        private readonly IProjectInspector _projectInspector;

        public HostPublisher(HostingOptions options, IProjectInspector projectInspector)
        {
            _options = options;
            _projectInspector = projectInspector;
        }

        public void PrepareHost(int port)
        {
            string path = _options.GetHostPath(port);
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            Directory.CreateDirectory(path);
        }

        public void PublishProject(int port, string projectDirectory)
        {
            if (string.IsNullOrWhiteSpace(projectDirectory))
                throw new InvalidOperationException("Project directory is not set.");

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

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            string stdout = stdoutTask.GetAwaiter().GetResult();

            if (process.ExitCode != 0)
                throw new Exception($"Publish failed with exit code {process.ExitCode}.\n{stderr}\n{stdout}".Trim());
        }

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

    }
}
