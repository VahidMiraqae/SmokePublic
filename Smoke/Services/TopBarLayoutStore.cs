using System.IO;
using System.Text.Json;
using Smoke.Storage;

namespace Smoke.Services;

/// <summary>
/// Where the top bar sits on this PC: its last position, which edge it is docked to, and whether it stands up. Kept as
/// one small document in the workspace store, so the workspace backup and the version tags cover it like everything else.
/// </summary>
/// <remarks>
/// It used to be a loose <c>topbar.json</c> in the workspace root (%LocalAppData%\Smoke). That file is copied into the
/// store once per instance (see <see cref="KvStores.ImportRootFile"/>) and left where it is as the rollback. The document
/// names a place on this screen, so it is never synced (<see cref="Smoke.Sync.DataSync.LocalOnly"/>).
/// </remarks>
public sealed class TopBarLayoutStore
{
    private const string Key = RootDocuments.TopBarKey;

    /// <summary>The bar's place, as it is kept. Edge is null in documents written before the bar could dock.</summary>
    public sealed record SavedPosition(double Left, double Top, string? Edge = null, bool Vertical = false);

    private readonly IKvStore _kv;

    public TopBarLayoutStore() : this(Smoke.Data.KvStore.Shared, LegacyPath()) { }

    /// <summary>The store the document lives in, and the file it used to be - separate so a test can use a temporary workspace.</summary>
    internal TopBarLayoutStore(IKvStore store, string legacyPath)
    {
        _kv = store;
        store.ImportRootFile(Key, legacyPath); // once per instance, never on every read
    }

    /// <summary>The old document's place: the workspace root of the Default workspace, where the bar has always kept it.</summary>
    private static string LegacyPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Smoke",
        "topbar.json");

    /// <summary>The bar's saved place, or null when nothing is stored - the caller then centres the bar on the top edge.</summary>
    public SavedPosition? Load()
    {
        try
        {
            var (value, _) = _kv.Get(Key);
            return value.ValueKind == JsonValueKind.Object ? value.Deserialize<SavedPosition>() : null;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("top bar position", ex);
            return null;
        }
    }

    /// <summary>Remembers where the bar is. Best effort; the bar still works without it.</summary>
    public void Save(SavedPosition position)
    {
        try { _kv.Put(Key, JsonSerializer.SerializeToElement(position)); }
        catch (Exception ex) { ErrorLog.Write("top bar position", ex); }
    }
}
