using System.IO;
using System.Text.Json;
using Smoke.Data;
using Smoke.AiGateway.Models;

namespace Smoke.AiGateway.Services;

/// <summary>
/// Loads and saves the AI gateway settings, and the clients last seen on each slot, under
/// %AppData%\Smoke\AiGateway. The owners file is what lets an idle slot keep showing the client
/// that will most likely come back to it after Smoke restarts.
/// </summary>
public sealed class GatewaySettingsStore
{
    private static string Dir => Path.Combine(DataWorkspaces.RoamingRoot, "AiGateway");
    private static string SettingsPath => Path.Combine(Dir, "settings.json");
    private static string OwnersPath => Path.Combine(Dir, "owners.json");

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
}
