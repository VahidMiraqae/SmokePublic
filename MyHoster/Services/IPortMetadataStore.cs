using System.Collections.Generic;
using MyHoster.Models;

namespace MyHoster.Services
{
    /// <summary>Persists per-port metadata (project/UI source, git snapshot) captured at publish time.</summary>
    public interface IPortMetadataStore
    {
        IReadOnlyList<PortMetadata> GetAll();
        PortMetadata? Get(int port);
        void Upsert(PortMetadata metadata);
        void Remove(int port);
    }
}
