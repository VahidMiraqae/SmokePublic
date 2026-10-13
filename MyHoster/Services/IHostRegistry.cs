using System.Collections.Generic;
using MyHoster.Models;

namespace MyHoster.Services
{
    /// <summary>Persists the PID of each started host so running hosts survive an app restart.</summary>
    public interface IHostRegistry
    {
        IReadOnlyList<HostRecord> GetAll();
        void Upsert(HostRecord record);
        void Remove(int port);
    }
}
