using System;

namespace AShort.Hoster.Models
{
    public class PortMetadata
    {
        public int Port { get; set; }
        public string? ProjectDirectory { get; set; }
        public string? UiSourceDirectory { get; set; }
        public string? GitBranch { get; set; }
        public string? GitCommit { get; set; }
        public string? GitMessage { get; set; }
        public DateTime PublishedUtc { get; set; }
    }
}
