using System.IO;

namespace MyHoster.Services
{
    /// <summary>
    /// Centralized paths, filenames, and defaults for the hosting workflow. Defaults preserve the
    /// values previously hardcoded in <c>HostMaker</c>.
    /// </summary>
    public class HostingOptions
    {
        /// <summary>Base folder for per-port host folders. Editable at runtime (set from settings on startup).</summary>
        public string HostRootDirectory { get; set; } = @"D:\vahid\My Hosts";

        public string DefaultProjectDirectory { get; init; } = @"C:\Users\Vahid\source\repos\RTProSLWeb\RTProSL.Presentation";
        public string DefaultUiSourceDirectory { get; init; } = @"Q:\Releases\Production\wwwroot";
        public string ProjectWwwrootDirectory { get; init; } = "wwwroot";
        public string AppSettingsDevelopmentFileName { get; init; } = "appsettings.Development.json";
        public string HostLogFileName { get; init; } = "host.log";
        public string[] UiCopyExcludes { get; init; } = new[] { "_content" };

        /// <summary>Full path of a port's host folder under <see cref="HostRootDirectory"/>.</summary>
        public string GetHostPath(int port) => Path.Combine(HostRootDirectory, port.ToString());
    }
}
