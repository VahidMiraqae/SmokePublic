using System.Collections.Generic;

namespace AShort.Hoster.Models
{
    public class AppSettings
    {
        public string? HostRootDirectory { get; set; }

        public string? ProjectDirectory { get; set; }
        public List<string> RecentProjectDirectories { get; set; } = new List<string>();
    }
}
