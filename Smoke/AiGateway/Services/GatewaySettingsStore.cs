using System.IO;
using System.Text.Json;
using Smoke.Data;
using Smoke.AiGateway.Models;

namespace Smoke.AiGateway.Services;

/// <summary>
/// Loads and saves the AI gateway settings, the clients last seen on each slot, and the SSH host keys
/// that were accepted, under %AppData%\Smoke\AiGateway. The owners file is what lets an idle slot keep
/// showing the client that will most likely come back to it after Smoke restarts; the host key file is
/// what stops another machine from being handed the user's SSH keys.
/// </summary>
public sealed class GatewaySettingsStore
{
    private static string Dir => Path.Combine(DataWorkspaces.RoamingRoot, "AiGateway");
    private static string SettingsPath => Path.Combine(Dir, "settings.json");
    private static string OwnersPath => Path.Combine(Dir, "owners.json");
    private static string HostKeysFile => Path.Combine(Dir, "hostkeys.json");

    /// <summary>Where the accepted server keys are kept, so one can be removed when a key really changes.</summary>
    public string HostKeyPath => HostKeysFile;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly object _gate = new();

    public GatewaySettings Load()
    {
        lock (_gate)
            return JsonFile.LoadOrDefault(SettingsPath, () => new GatewaySettings());
    }

    public void Save(GatewaySettings settings)
    {
        lock (_gate)
        {
            try { JsonFile.WriteAtomic(SettingsPath, JsonSerializer.Serialize(settings, Json)); }
            catch { /* best effort: the manager keeps its in-memory copy for this session */ }
        }
    }

    public List<SlotOwner> LoadOwners()
    {
        lock (_gate)
            return JsonFile.LoadOrDefault(OwnersPath, () => new List<SlotOwner>());
    }

    public void SaveOwners(IEnumerable<SlotOwner> owners)
    {
        lock (_gate)
        {
            try { JsonFile.WriteAtomic(OwnersPath, JsonSerializer.Serialize(owners, Json)); }
            catch { /* best effort */ }
        }
    }

    /// <summary>The host key Smoke accepted for this server, or null the first time it is met.</summary>
    public string? LoadHostKey(string host)
    {
        lock (_gate)
            return HostKeys().TryGetValue(host, out var fingerprint) ? fingerprint : null;
    }

    public void SaveHostKey(string host, string fingerprint)
    {
        lock (_gate)
        {
            var keys = HostKeys();
            keys[host] = fingerprint;
            try { JsonFile.WriteAtomic(HostKeysFile, JsonSerializer.Serialize(keys, Json)); }
            catch { /* best effort */ }
        }
    }

    private Dictionary<string, string> HostKeys() =>
        JsonFile.LoadOrDefault(HostKeysFile, () => new Dictionary<string, string>());
}
