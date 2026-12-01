using System;
using System.IO;

namespace Smoke.Hoster.Services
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

        /// <summary>Upper bound for a single 'dotnet publish' run.</summary>
        public TimeSpan PublishTimeout { get; init; } = TimeSpan.FromMinutes(10);

        /// <summary>Host log size at which the current log is moved to <see cref="HostLogFileName"/>.1.</summary>
        public long MaxHostLogBytes { get; init; } = 5 * 1024 * 1024;

        public string GetHostPath(int port) => Path.Combine(HostRootDirectory, port.ToString());
    }
}
