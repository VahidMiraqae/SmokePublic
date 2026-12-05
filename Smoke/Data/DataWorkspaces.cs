using System.IO;
using System.Text.Json;

namespace Smoke.Data;

public sealed class DataWorkspace
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// Named data sets (for example Home and Work). The list and the active id live in %LocalAppData%\Smoke\workspaces.json,
/// which is never synced. The Default workspace keeps the existing roots, so no data moves when it is first used.
/// Other workspaces live under %LocalAppData%\Smoke\workspaces\&lt;id&gt;\local and \roaming.
/// </summary>
public static class DataWorkspaces
{
    public const string DefaultId = "default";
    private const int MaxNameLength = 50;
    private static readonly object Lock = new();

    internal sealed class Registry
    {
        public string Active { get; set; } = DefaultId;
        public List<DataWorkspace> Items { get; set; } = new();
    }

    private static string LocalBase => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Smoke");

    private static string RegistryPath => Path.Combine(LocalBase, "workspaces.json");

    /// <summary>Local data root (%LocalAppData%\Smoke) of the active workspace.</summary>
    public static string LocalRoot => LocalRootFor(ActiveId);

    /// <summary>Roaming data root (%AppData%\Smoke) of the active workspace.</summary>
    public static string RoamingRoot => RoamingRootFor(ActiveId);

    public static string LocalRootFor(string id) =>
        IsDefault(id) ? LocalBase : Path.Combine(LocalBase, "workspaces", id, "local");

    public static string RoamingRootFor(string id) => IsDefault(id)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Smoke")
        : Path.Combine(LocalBase, "workspaces", id, "roaming");

    // Read once per process. Switching a workspace restarts Smoke, so every store starts on the new data.
    private static string? _activeId;
    private static string? _activeName;

    public static string ActiveId
    {
        get
        {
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
        _activeName = IsDefault(id) ? "Default" : reg.Items.FirstOrDefault(i => i.Id == id)?.Name ?? "Default";
    }

    /// <summary>GitHub repository used by sync for a workspace. The Default workspace keeps smoke-data.</summary>
    public static string SyncRepoName(string id, string name) =>
        IsDefault(id) ? "smoke-data" : "smoke-data-" + Slug(name);

    private static string Slug(string name)
    {
        var chars = name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars).Trim('-');
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Length == 0 ? "workspace" : slug;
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

    public static void Rename(string id, string name)
    {
        var clean = Clean(name);
        lock (Lock)
        {
            var reg = Load();
            var item = Find(reg, id);
            EnsureUniqueName(reg, clean, exceptId: id);
            item.Name = clean;
            Save(reg);
        }
    }

    /// <summary>Removes the workspace and its folders. The active and the Default workspaces cannot be deleted.</summary>
    public static void Delete(string id)
    {
        lock (Lock)
        {
            var reg = Load();
            if (IsDefault(id)) throw new InvalidOperationException("The Default workspace cannot be deleted.");
            if (reg.Active == id) throw new InvalidOperationException("Switch to another workspace before deleting this one.");
            Find(reg, id);
            reg.Items.RemoveAll(i => i.Id == id);
            Save(reg);
            var folder = Path.Combine(LocalBase, "workspaces", id);
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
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
        var taken = string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase) && exceptId is null
            || reg.Items.Any(i => i.Id != exceptId && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
        if (taken) throw new ArgumentException($"A workspace named '{name}' already exists.");
    }

    private static IEnumerable<DataWorkspace> Ordered(Registry reg) =>
        new[] { new DataWorkspace { Id = DefaultId, Name = "Default" } }
            .Concat(reg.Items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase));

    private static DataWorkspace Copy(DataWorkspace i) => new() { Id = i.Id, Name = i.Name };

    private static Registry Load()
    {
        var reg = JsonFile.LoadOrDefault(RegistryPath, () => new Registry());
        reg.Items ??= new List<DataWorkspace>();
        reg.Items.RemoveAll(i => string.IsNullOrEmpty(i.Id) || IsDefault(i.Id));
        // A registry that points at a workspace that no longer exists falls back to Default.
        if (!IsDefault(reg.Active) && !reg.Items.Any(i => i.Id == reg.Active)) reg.Active = DefaultId;
        return reg;
    }

    private static void Save(Registry reg)
    {
        Directory.CreateDirectory(LocalBase);
        JsonFile.WriteAtomic(RegistryPath, JsonSerializer.Serialize(reg, new JsonSerializerOptions { WriteIndented = true }));
    }
}
