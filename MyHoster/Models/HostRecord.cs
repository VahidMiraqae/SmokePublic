using System;

namespace MyHoster.Models
{
    /// <summary>A host process remembered across app restarts so it can be reconciled and stopped.</summary>
    public class HostRecord
    {
        public int Port { get; set; }
        public int Pid { get; set; }
        public DateTime StartTimeUtc { get; set; }
    }
}
