namespace AShort.Peers;

/// <summary>Peers heard from recently on the LAN. An entry expires when its peer stops announcing.</summary>
public sealed class PeerRegistry
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly Dictionary<string, PeerInfo> _peers = new();
    private readonly object _lock = new();
    private readonly Func<DateTime> _utcNow;

    public PeerRegistry(Func<DateTime>? utcNow = null) => _utcNow = utcNow ?? (() => DateTime.UtcNow);

    public void Seen(string id, string name, string address, int port)
    {
        lock (_lock) _peers[id] = new PeerInfo(id, name, address, port, _utcNow());
    }

    /// <summary>Peers heard from within the timeout, by name.</summary>
    public IReadOnlyList<PeerInfo> Live()
    {
        lock (_lock)
        {
            Prune();
            return _peers.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    /// <summary>The peer when it is still online, otherwise null.</summary>
    public PeerInfo? Find(string id)
    {
        lock (_lock)
        {
            Prune();
            return _peers.TryGetValue(id, out var peer) ? peer : null;
        }
    }

    private void Prune()
    {
        var cutoff = _utcNow() - Timeout;
        foreach (var id in _peers.Where(kv => kv.Value.LastSeenUtc < cutoff).Select(kv => kv.Key).ToList())
            _peers.Remove(id);
    }
}
