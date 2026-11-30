using System.IO;
using System.Text.Json;
using AShort.Data;

namespace AShort.Peers;

internal sealed class PeerIdentityDocument
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

/// <summary>This machine's peer id and the name other peers see. Stored in %LocalAppData%\AShort\Peers\identity.json.</summary>
public sealed class PeerIdentity
{
    public const int MaxNameLength = 40;

    private readonly string _path;
    private readonly object _lock = new();
    private readonly PeerIdentityDocument _doc;

    /// <param name="root">Folder for identity.json. Defaults to %LocalAppData%\AShort\Peers.</param>
    public PeerIdentity(string? root = null)
    {
        _path = Path.Combine(root ?? Path.Combine(AppDir.Root, "Peers"), "identity.json");
        var fresh = !File.Exists(_path);
        _doc = JsonFile.LoadOrDefault(_path, () => new PeerIdentityDocument());
        if (string.IsNullOrEmpty(_doc.Id)) { _doc.Id = Guid.NewGuid().ToString("N"); fresh = true; }
        if (string.IsNullOrWhiteSpace(_doc.Name)) { _doc.Name = DefaultName(); fresh = true; }
        if (fresh) Save();
    }

    public string Id => _doc.Id;

    public string Name
    {
        get { lock (_lock) return _doc.Name; }
    }

    public void Rename(string? name)
    {
        lock (_lock)
        {
            var clean = name?.Trim();
            _doc.Name = string.IsNullOrEmpty(clean) ? DefaultName() : CleanName(clean);
            Save();
        }
    }

    /// <summary>Trims a display name and clips it to <see cref="MaxNameLength"/>. Empty names get a placeholder.</summary>
    public static string CleanName(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length > MaxNameLength) trimmed = trimmed[..MaxNameLength];
        return trimmed.Length == 0 ? "Unnamed peer" : trimmed;
    }

    private static string DefaultName() => CleanName($"{Environment.UserName} on {Environment.MachineName}");

    private void Save() => JsonFile.WriteAtomic(_path, JsonSerializer.Serialize(_doc));
}
