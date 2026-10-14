using System.IO;

namespace AShort.Hoster.Services
{
    public class HostingOptions
    {
        public string HostRootDirectory { get; set; } = @"D:\vahid\temp\a-short-hoster";

        public string DefaultProjectDirectory { get; init; } = @"C:\Users\Vahid\source\repos\RTProSLWeb\RTProSL.Presentation";
        public string AppSettingsDevelopmentFileName { get; init; } = "appsettings.Development.json";
        public string HostLogFileName { get; init; } = "host.log";

        public string GetHostPath(int port) => Path.Combine(HostRootDirectory, port.ToString());
    }
}
