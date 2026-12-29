using System;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Smoke.Hoster.Services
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

            var psi = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = projectDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            foreach (var arg in new[] { "publish", projectPath, "-o", outputDir, "--configuration", "Release" })
                psi.ArgumentList.Add(arg);

            using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start 'dotnet publish'.");

            // Read both pipes asynchronously so the timeout below can fire while the publish is still writing.
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(_options.PublishTimeout))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                process.WaitForExit();
                throw new TimeoutException($"'dotnet publish' did not finish within {_options.PublishTimeout.TotalMinutes:0} minutes and was stopped.");
            }
            string stderr = stderrTask.GetAwaiter().GetResult();
            string stdout = stdoutTask.GetAwaiter().GetResult();

            if (process.ExitCode != 0)
                throw new Exception($"Publish failed with exit code {process.ExitCode}.\n{stderr}\n{stdout}".Trim());
        }

        public void ChangeAppId(int port)
        {
            string hostPath = _options.GetHostPath(port);
            string appSettingsPath = Path.Combine(hostPath, _options.AppSettingsDevelopmentFileName);
            // Apps without a development settings file have no broker id to change.
            if (!File.Exists(appSettingsPath)) return;

            JObject root = JObject.Parse(File.ReadAllText(appSettingsPath));
            if (root["ServiceBrokerOptions"] is not JObject serviceBrokerOptions)
            {
                serviceBrokerOptions = new JObject();
                root["ServiceBrokerOptions"] = serviceBrokerOptions;
            }

            serviceBrokerOptions["ApplicationServiceBrokerId"] = Guid.NewGuid().ToString();
            Smoke.Data.JsonFile.WriteAtomic(appSettingsPath, JsonConvert.SerializeObject(root, Formatting.Indented));
        }

    }
}
