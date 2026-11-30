using System;

namespace Smoke.Hoster.Models
{
    public class HostRecord
    {
        public int Port { get; set; }
        public int Pid { get; set; }
        public DateTime StartTimeUtc { get; set; }
    }
}
