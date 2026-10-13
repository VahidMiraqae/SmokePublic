using System.Collections.Generic;
using AShort.Hoster.Models;

namespace AShort.Hoster.Services
{
    public interface IPortMetadataStore
    {
        IReadOnlyList<PortMetadata> GetAll();
        PortMetadata? Get(int port);
        void Upsert(PortMetadata metadata);
        void Remove(int port);
    }
}
