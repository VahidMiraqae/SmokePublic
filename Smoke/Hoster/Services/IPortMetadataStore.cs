using System.Collections.Generic;
using Smoke.Hoster.Models;

namespace Smoke.Hoster.Services
{
    public interface IPortMetadataStore
    {
        IReadOnlyList<PortMetadata> GetAll();
        PortMetadata? Get(int port);
        void Upsert(PortMetadata metadata);
        void Remove(int port);
    }
}
