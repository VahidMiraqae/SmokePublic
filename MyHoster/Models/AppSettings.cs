using System.Collections.Generic;

namespace MyHoster.Models
{
    /// <summary>User settings persisted between runs. Serialized by <c>SettingsStore</c>.</summary>
    public class AppSettings
    {
        public string? HostRootDirectory { get; set; }

        public string? ProjectDirectory { get; set; }
        public List<string> RecentProjectDirectories { get; set; } = new List<string>();

        public string? UiSourceDirectory { get; set; }
        public List<string> RecentUiSourceDirectories { get; set; } = new List<string>();
    }
}
