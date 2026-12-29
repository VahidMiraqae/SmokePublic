using System.IO;
using System.Text.Json;

namespace Smoke.Data;

public sealed class DataWorkspace
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>Id of this workspace's folder in the GitHub data repository, or null when it is not linked to one.</summary>
    public string? RemoteId { get; set; }
}

/// <summary>
/// Named data sets (for example Home and Work). The list and the active id live in %LocalAppData%\Smoke\workspaces.json,
/// which is never synced. The Default workspace keeps the existing roots, so no data moves when it is first used.
/// Other workspaces live under %LocalAppData%\Smoke\workspaces\&lt;id&gt;\local and \roaming.
/// </summary>
public static class DataWorkspaces
{
    /// <summary>Id of the Default workspace. It is a fixed GUID because its data stays in the original roots; its name can change.</summary>
    public const string DefaultId = "00000000000000000000000000000000";
    private const int MaxNameLength = 50;
    private static readonly object Lock = new();

    /// <summary>The one GitHub repository that holds every workspace of the account.</summary>
    public const string SyncRepo = "smoke-data";

    internal sealed class Registry
    {
        public string Active { get; set; } = DefaultId;
        public string? DefaultName { get; set; }
        public string? DefaultRemoteId { get; set; }
        /// <summary>True once the user deleted the Default workspace; it then leaves the list until no workspace is left.</summary>
        public bool DefaultDeleted { get; set; }
        /// <summary>The GitHub account this PC is connected to. It is per PC, so every workspace can use it.</summary>
        public string? GitHubOwner { get; set; }
        public string? GitHubTarget { get; set; }
        public List<DataWorkspace> Items { get; set; } = new();
    }

    private static string LocalBase => Path.Combine(
        Smoke.Data.DataFolders.Local, "Smoke");

    /// <summary>
    /// %LocalAppData%\Smoke: the root that holds every workspace's folder and the shared registry. Needed by anything
    /// that works beside the workspaces rather than inside one - snapshots, for example, which must not be deleted
    /// together with the workspace they were taken from.
    /// </summary>
    public static string LocalBasePath => LocalBase;

    private static string RegistryPath => Path.Combine(LocalBase, "workspaces.json");

    /// <summary>Local data root (%LocalAppData%\Smoke) of the active workspace.</summary>
    public static string LocalRoot => LocalRootFor(ActiveId);

    /// <summary>Roaming data root (%AppData%\Smoke) of the active workspace.</summary>
    public static string RoamingRoot => RoamingRootFor(ActiveId);

    public static string LocalRootFor(string id) =>
        IsDefault(id) ? LocalBase : Path.Combine(LocalBase, "workspaces", id, "local");

    public static string RoamingRootFor(string id) => IsDefault(id)
        ? Path.Combine(Smoke.Data.DataFolders.Roaming, "Smoke")
        : Path.Combine(LocalBase, "workspaces", id, "roaming");

    // Read once per process. Switching a workspace restarts Smoke, so every store starts on the new data.
    private static string? _activeId;
    private static string? _activeName;

    /// <summary>
    /// The workspace a test made active, seen only by the code that test runs: tests run side by side in one process, so
    /// switching the real active workspace would move the others' data under them. Null in the app.
    /// </summary>
    private static readonly AsyncLocal<TestWorkspace?> InTest = new();

    internal static TestWorkspace? TestScope => InTest.Value;

    /// <summary>
    /// Makes a workspace active for the calling test until the result is disposed. Everything that asks for the active
    /// workspace - <see cref="LocalRoot"/>, <see cref="AppDir"/>, <see cref="KvStore"/> and every store built with its
    /// real constructor - then uses that workspace's own folders and database.
    /// </summary>
    internal static TestWorkspace UseInTest(string id) => InTest.Value = new TestWorkspace(id, () => InTest.Value = null);

    internal sealed class TestWorkspace(string id, Action leave) : IDisposable
    {
        private readonly Lazy<Smoke.Storage.IKvStore> _store = new(() => KvStore.OpenFor(LocalRootFor(id)));

        public string Id => id;
        public Smoke.Storage.IKvStore Store => _store.Value;

        public void Dispose()
        {
            if (_store.IsValueCreated) _store.Value.Dispose();
            leave();
        }
    }

    public static string ActiveId
    {
        get
        {
            if (TestScope is { } test) return test.Id;
            lock (Lock)
            {
                if (_activeId is null) Activate(Load().Active);
                return _activeId!;
            }
        }
    }

    /// <summary>Name of the active workspace ("Default" for the Default workspace).</summary>
    public static string ActiveName
    {
        get
        {
            lock (Lock)
            {
                if (_activeId is null) Activate(Load().Active);
                return _activeName!;
            }
        }
    }

    private static void Activate(string id)
    {
        var reg = Load();
        _activeId = id;
        _activeName = IsDefault(id) ? DefaultNameOf(reg) : reg.Items.FirstOrDefault(i => i.Id == id)?.Name ?? DefaultNameOf(reg);
    }

    /// <summary>GitHub id of the active workspace, or null when it is not linked to one yet.</summary>
    public static string? ActiveRemoteId
    {
        get
        {
            lock (Lock)
            {
                var reg = Load();
                return IsDefault(ActiveId) ? reg.DefaultRemoteId : reg.Items.FirstOrDefault(i => i.Id == ActiveId)?.RemoteId;
            }
        }
    }

    /// <summary>Links a local workspace to a GitHub workspace folder, or unlinks it when remoteId is null.</summary>
    public static void SetRemoteId(string id, string? remoteId)
    {
        lock (Lock)
        {
            var reg = Load();
            if (IsDefault(id)) reg.DefaultRemoteId = remoteId;
            else Find(reg, id).RemoteId = remoteId;
            Save(reg);
        }
    }

    /// <summary>The local workspace linked to a GitHub workspace folder, or null when this PC has not loaded it.</summary>
    public static DataWorkspace? FindByRemoteId(string remoteId)
    {
        lock (Lock)
        {
            var reg = Load();
            if (reg.DefaultRemoteId == remoteId) return Copy(new DataWorkspace { Id = DefaultId, Name = DefaultNameOf(reg), RemoteId = remoteId });
            var item = reg.Items.FirstOrDefault(i => i.RemoteId == remoteId);
            return item is null ? null : Copy(item);
        }
    }

    /// <summary>Adds a local workspace for a GitHub workspace this PC has not loaded before. A name already in use gets a number.</summary>
    public static DataWorkspace AddLinked(string name, string remoteId)
    {
        lock (Lock)
        {
            var reg = Load();
            var clean = Clean(name);
            var unique = clean;
            for (var n = 2; Taken(reg, unique, null); n++) unique = $"{clean} ({n})";
            var item = new DataWorkspace { Id = Guid.NewGuid().ToString("N"), Name = unique, RemoteId = remoteId };
            reg.Items.Add(item);
            Save(reg);
            return Copy(item);
        }
    }

    /// <summary>Shows a new name for the local workspace linked to a GitHub workspace, if this PC has it.</summary>
    public static void RenameLinked(string remoteId, string name)
    {
        lock (Lock)
        {
            var reg = Load();
            var clean = Clean(name);
            if (reg.DefaultRemoteId == remoteId)
            {
                if (!Taken(reg, clean, DefaultId)) reg.DefaultName = clean;
                Save(reg);
                return;
            }
            var item = reg.Items.FirstOrDefault(i => i.RemoteId == remoteId);
            if (item is null) return;
            if (Taken(reg, clean, item.Id)) return;
            item.Name = clean;
            Save(reg);
        }
    }

    /// <summary>Forgets the link for a GitHub workspace on this PC. The local data stays.</summary>
    public static void UnlinkRemote(string remoteId)
    {
        lock (Lock)
        {
            var reg = Load();
            if (reg.DefaultRemoteId == remoteId) reg.DefaultRemoteId = null;
            foreach (var item in reg.Items.Where(i => i.RemoteId == remoteId)) item.RemoteId = null;
            Save(reg);
        }
    }

    public static List<DataWorkspace> All()
    {
        lock (Lock)
        {
            var reg = Load();
            return Ordered(reg).Select(Copy).ToList();
        }
    }

    public static DataWorkspace Create(string name)
    {
        var clean = Clean(name);
        lock (Lock)
        {
            var reg = Load();
            EnsureUniqueName(reg, clean, exceptId: null);
            var item = new DataWorkspace { Id = Guid.NewGuid().ToString("N"), Name = clean };
            reg.Items.Add(item);
            Save(reg);
            return Copy(item);
        }
    }

    /// <summary>Gives a workspace a new name. The Default workspace can be renamed too; its id does not change.</summary>
    public static void Rename(string id, string name)
    {
        var clean = Clean(name);
        lock (Lock)
        {
            var reg = Load();
            if (!IsDefault(id)) Find(reg, id);
            EnsureUniqueName(reg, clean, exceptId: id);
            if (IsDefault(id)) reg.DefaultName = clean;
            else Find(reg, id).Name = clean;
            Save(reg);
        }
    }

    /// <summary>
    /// Removes the workspace and its folders. The active workspace cannot be deleted. The Default workspace can be,
    /// once another one is in use; its data is the local base root, so only the entries the whole app shares stay.
    /// </summary>
    public static void Delete(string id)
    {
        lock (Lock)
        {
            var reg = Load();
            if (reg.Active == id) throw new InvalidOperationException("Switch to another workspace before deleting this one.");
            if (IsDefault(id))
            {
                if (reg.Items.Count == 0) throw new InvalidOperationException("The Default workspace cannot be deleted when it is the only workspace.");
                var failed = new List<string>();
                DeleteDefaultData(failed);
                if (failed.Count > 0)
                    throw new InvalidOperationException("Some of the Default workspace's files could not be deleted (" + string.Join(", ", failed.Take(5)) + "). Close what is using them and try again.");
                reg.DefaultDeleted = true;
                reg.DefaultName = null;
                reg.DefaultRemoteId = null;
                Save(reg);
                return;
            }
            Find(reg, id);
            reg.Items.RemoveAll(i => i.Id == id);
            Save(reg);
            var folder = Path.Combine(LocalBase, "workspaces", id);
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);

            // A workspace's snapshots are kept outside its folder so that deleting the workspace cannot destroy the
            // copies that would let it be rebuilt. They still belong to that workspace, so they go with it.
            var copies = Smoke.Storage.Snapshot.FolderFor(LocalBase, id);
            if (Directory.Exists(copies)) Directory.Delete(copies, recursive: true);
        }
    }

    /// <summary>Names at the local base root that belong to the app as a whole, not to the Default workspace.</summary>
    private static readonly string[] SharedAtBase =
        ["workspaces", "workspaces.json", "backups", "WebView2", "sync-passphrase.bin", "sync-encryption-seen.txt", "topbar.json", "migration.json"];

    private static bool IsSharedAtBase(string name) =>
        SharedAtBase.Contains(name, StringComparer.OrdinalIgnoreCase)
        || name.StartsWith("workspaces.json.corrupt-", StringComparison.OrdinalIgnoreCase);

    /// <summary>Deletes the Default workspace's own data at the local base and roaming roots, leaving what the app shares.</summary>
    private static void DeleteDefaultData(List<string> failed)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(LocalBase))
            if (!IsSharedAtBase(Path.GetFileName(entry)))
                DeletePath(entry, failed);

        var copies = Smoke.Storage.Snapshot.FolderFor(LocalBase, DefaultId);
        if (Directory.Exists(copies)) DeletePath(copies, failed);

        var roaming = RoamingRootFor(DefaultId);
        if (Directory.Exists(roaming))
            foreach (var entry in Directory.EnumerateFileSystemEntries(roaming))
                DeletePath(entry, failed);
    }

    private static void DeletePath(string path, List<string> failed)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed.Add(Path.GetFileName(path));
        }
    }

    /// <summary>The GitHub account this PC is connected to: owner and token target. Both are null when not connected.</summary>
    public static (string? Owner, string? Target) GitHubAccount()
    {
        lock (Lock)
        {
            var reg = Load();
            return (reg.GitHubOwner, reg.GitHubTarget);
        }
    }

    public static void SetGitHubAccount(string? owner, string? target)
    {
        lock (Lock)
        {
            var reg = Load();
            reg.GitHubOwner = owner;
            reg.GitHubTarget = target;
            Save(reg);
        }
    }

    /// <summary>Makes the workspace active. Takes effect when the stores next read their paths.</summary>
    public static void SetActive(string id)
    {
        lock (Lock)
        {
            var reg = Load();
            if (!IsDefault(id)) Find(reg, id);
            reg.Active = IsDefault(id) ? DefaultId : id;
            Save(reg);
            Activate(reg.Active);
        }
    }

    private static bool IsDefault(string id) => string.Equals(id, DefaultId, StringComparison.Ordinal);

    private static DataWorkspace Find(Registry reg, string id)
    {
        var item = reg.Items.FirstOrDefault(i => i.Id == id);
        return item ?? throw new InvalidOperationException("That workspace does not exist.");
    }

    private static string Clean(string name)
    {
        var clean = (name ?? string.Empty).Trim();
        if (clean.Length == 0) throw new ArgumentException("Name is required.");
        if (clean.Length > MaxNameLength) throw new ArgumentException($"Name must be at most {MaxNameLength} characters.");
        return clean;
    }

    private static void EnsureUniqueName(Registry reg, string name, string? exceptId)
    {
        if (Taken(reg, name, exceptId)) throw new ArgumentException($"A workspace named '{name}' already exists.");
    }

    private static string DefaultNameOf(Registry reg) => string.IsNullOrWhiteSpace(reg.DefaultName) ? "Default" : reg.DefaultName;

    private static bool Taken(Registry reg, string name, string? exceptId) =>
        (!reg.DefaultDeleted && !IsDefault(exceptId ?? string.Empty) && string.Equals(name, DefaultNameOf(reg), StringComparison.OrdinalIgnoreCase))
        || reg.Items.Any(i => i.Id != exceptId && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<DataWorkspace> Ordered(Registry reg) =>
        (reg.DefaultDeleted
            ? []
            : new[] { new DataWorkspace { Id = DefaultId, Name = DefaultNameOf(reg), RemoteId = reg.DefaultRemoteId } })
            .Concat(reg.Items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase));

    private static DataWorkspace Copy(DataWorkspace i) => new() { Id = i.Id, Name = i.Name, RemoteId = i.RemoteId };

    private static Registry Load()
    {
        var reg = JsonFile.LoadOrDefault(RegistryPath, () => new Registry());
        reg.Items ??= new List<DataWorkspace>();
        reg.Items.RemoveAll(i => string.IsNullOrEmpty(i.Id) || IsDefault(i.Id));
        // A registry that has no workspace left gets the Default workspace back, so there is always one to use.
        if (reg.DefaultDeleted && reg.Items.Count == 0) reg.DefaultDeleted = false;
        // A registry that points at a workspace that no longer exists falls back to Default, or to the first one left.
        if (!IsDefault(reg.Active) && !reg.Items.Any(i => i.Id == reg.Active))
            reg.Active = reg.DefaultDeleted ? reg.Items[0].Id : DefaultId;
        return reg;
    }

    private static void Save(Registry reg)
    {
        Directory.CreateDirectory(LocalBase);
        JsonFile.WriteAtomic(RegistryPath, JsonSerializer.Serialize(reg, new JsonSerializerOptions { WriteIndented = true }));
    }
}
