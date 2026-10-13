using System.Collections.Generic;
using AShort.Hoster.Models;

namespace AShort.Hoster.Services
{
    public interface IHostRegistry
    {
        IReadOnlyList<HostRecord> GetAll();
        void Upsert(HostRecord record);
        void Remove(int port);
    }
}
