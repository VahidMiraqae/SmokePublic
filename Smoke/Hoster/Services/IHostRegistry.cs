using System.Collections.Generic;
using Smoke.Hoster.Models;

namespace Smoke.Hoster.Services
{
    public interface IHostRegistry
    {
        IReadOnlyList<HostRecord> GetAll();
        void Upsert(HostRecord record);
        void Remove(int port);
    }
}
