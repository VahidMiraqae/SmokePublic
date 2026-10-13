using System.IO;

namespace AShort.Hoster.Services
{
    public class HostingOptions
    {
        public string HostRootDirectory { get; set; } = @"D:\vahid\temp\a-short-hoster";

        public string DefaultProjectDirectory { get; init; } = @"C:\Users\Vahid\source\repos\RTProSLWeb\RTProSL.Presentation";
        public string DefaultUiSourceDirectory { get; init; } = @"Q:\Releases\Production\wwwroot";
        public string ProjectWwwrootDirectory { get; init; } = "wwwroot";
        public string AppSettingsDevelopmentFileName { get; init; } = "appsettings.Development.json";
        public string HostLogFileName { get; init; } = "host.log";
        public string[] UiCopyExcludes { get; init; } = new[] { "_content" };

        public string GetHostPath(int port) => Path.Combine(HostRootDirectory, port.ToString());
    }
}
