using System;
using System.IO;

namespace AShort.Hoster.Services
{
    public class HostingOptions
    {
        /// <summary>Portable per-user default: %LOCALAPPDATA%\AShort\Hosts (one subfolder per port).</summary>
        public static string DefaultHostRootDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AShort", "Hosts");

        public string HostRootDirectory { get; set; } = DefaultHostRootDirectory;

        // No universal default; the user picks a real project via the UI.
        public string DefaultProjectDirectory { get; init; } = string.Empty;
        public string AppSettingsDevelopmentFileName { get; init; } = "appsettings.Development.json";
        public string HostLogFileName { get; init; } = "host.log";

        public string GetHostPath(int port) => Path.Combine(HostRootDirectory, port.ToString());
    }
}
