using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AShort.Data;

internal static class AppDir
{
    public static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AShort");
}

/// <summary>Generic per-key JSON documents (todos, timers, clocks, saved requests, ...) under %LocalAppData%\AShort\data.</summary>
public static class KvStore
{
    private static readonly string Dir = Path.Combine(AppDir.Root, "data");
    private static readonly object Lock = new();

    private static string PathFor(string key)
    {
        var safe = new string(key.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray());
        if (safe.Length == 0 || safe.Length > 100) throw new ArgumentException("Invalid key.");
        return Path.Combine(Dir, safe + ".json");
    }

    public static Dictionary<string, JsonElement> All()
    {
        var result = new Dictionary<string, JsonElement>();
        lock (Lock)
        {
            if (!Directory.Exists(Dir)) return result;
            foreach (var f in Directory.GetFiles(Dir, "*.json"))
            {
                try { result[Path.GetFileNameWithoutExtension(f)] = JsonDocument.Parse(File.ReadAllText(f)).RootElement.Clone(); }
                catch { /* skip unreadable */ }
            }
        }
        return result;
    }

    public static void Put(string key, JsonElement value)
    {
        lock (Lock)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(PathFor(key), value.GetRawText());
        }
    }
}

public sealed class NotificationEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTime TimeUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>History of every toast shown (newest first, capped).</summary>
public static class NotificationLog
{
    private const int Max = 300;
    private static readonly string FilePath = Path.Combine(AppDir.Root, "notifications.json");
    private static readonly object Lock = new();
    private static List<NotificationEntry>? _items;

    private static List<NotificationEntry> Items()
    {
        if (_items != null) return _items;
        try { _items = File.Exists(FilePath) ? JsonSerializer.Deserialize<List<NotificationEntry>>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch { _items = new(); }
        return _items;
    }

    private static void Save()
    {
        Directory.CreateDirectory(AppDir.Root);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(_items));
    }

    public static void Add(string title, string body)
    {
        lock (Lock)
        {
            var items = Items();
            items.Insert(0, new NotificationEntry { Title = title, Body = body.Length > 2000 ? body[..2000] : body });
            if (items.Count > Max) items.RemoveRange(Max, items.Count - Max);
            Save();
        }
    }

    public static List<NotificationEntry> All() { lock (Lock) return Items().ToList(); }
    public static void Remove(string id) { lock (Lock) { Items().RemoveAll(n => n.Id == id); Save(); } }
    public static void Clear() { lock (Lock) { Items().Clear(); Save(); } }
}

public sealed class VaultEntry
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    /// <summary>Secret encrypted with Windows DPAPI (current user), base64.</summary>
    public string Protected { get; set; } = string.Empty;
}

/// <summary>Named secrets encrypted at rest with DPAPI. The list never includes secret values.</summary>
public static class VaultStore
{
    private static readonly string FilePath = Path.Combine(AppDir.Root, "vault.json");
    private static readonly object Lock = new();
    private static List<VaultEntry>? _items;

    private static List<VaultEntry> Items()
    {
        if (_items != null) return _items;
        try { _items = File.Exists(FilePath) ? JsonSerializer.Deserialize<List<VaultEntry>>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch { _items = new(); }
        return _items;
    }

    private static void Save()
    {
        Directory.CreateDirectory(AppDir.Root);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(_items));
    }

    private static string Protect(string s) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(s), null, DataProtectionScope.CurrentUser));

    public static List<object> List()
    {
        lock (Lock)
            return Items().OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .Select(i => (object)new { i.Id, i.Name, i.Username, i.Url, i.Notes }).ToList();
    }

    /// <summary>Creates or updates. A null/empty secret keeps the existing secret on update.</summary>
    public static void Upsert(string? id, string name, string username, string url, string notes, string? secret)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name is required.");
        lock (Lock)
        {
            var item = id == null ? null : Items().FirstOrDefault(i => i.Id == id);
            if (item == null)
            {
                item = new VaultEntry { Id = Guid.NewGuid().ToString("N") };
                Items().Add(item);
            }
            item.Name = name.Trim(); item.Username = username; item.Url = url; item.Notes = notes;
            if (!string.IsNullOrEmpty(secret)) item.Protected = Protect(secret);
            Save();
        }
    }

    public static string? Reveal(string id)
    {
        lock (Lock)
        {
            var item = Items().FirstOrDefault(i => i.Id == id);
            if (item == null || item.Protected.Length == 0) return item == null ? null : string.Empty;
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(item.Protected), null, DataProtectionScope.CurrentUser));
        }
    }

    public static void Remove(string id) { lock (Lock) { Items().RemoveAll(i => i.Id == id); Save(); } }

    public static (string? Username, string? Secret)? RevealByName(string name)
    {
        string? id, user;
        lock (Lock)
        {
            var item = Items().FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            if (item == null) return null;
            id = item.Id; user = item.Username;
        }
        return (user, Reveal(id));
    }

    /// <summary>Replaces {{vault:Name}} with the secret and {{vault-user:Name}} with the username.</summary>
    public static string Expand(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains("{{vault", StringComparison.Ordinal)) return text ?? string.Empty;
        return System.Text.RegularExpressions.Regex.Replace(text, @"\{\{vault(-user)?:([^}]+)\}\}", m =>
        {
            var r = RevealByName(m.Groups[2].Value.Trim());
            if (r == null) throw new ArgumentException($"Vault entry '{m.Groups[2].Value.Trim()}' not found.");
            return m.Groups[1].Success ? r.Value.Username ?? string.Empty : r.Value.Secret ?? string.Empty;
        });
    }
}

public sealed class ClipEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = string.Empty;
    public bool Pinned { get; set; }
    public DateTime TimeUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Text clipboard history, captured by a UI-thread timer started in App. Newest first.</summary>
public static class ClipboardHistory
{
    private const int Max = 200, MaxLen = 20_000;
    private static readonly string FilePath = Path.Combine(AppDir.Root, "clipboard.json");
    private static readonly object Lock = new();
    private static List<ClipEntry>? _items;
    private static string? _last;
    private static System.Windows.Threading.DispatcherTimer? _timer;

    public static bool Paused { get; set; }

    private static List<ClipEntry> Items()
    {
        if (_items != null) return _items;
        try { _items = File.Exists(FilePath) ? JsonSerializer.Deserialize<List<ClipEntry>>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch { _items = new(); }
        return _items;
    }

    private static void Save()
    {
        Directory.CreateDirectory(AppDir.Root);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(_items));
    }

    /// <summary>Call on the UI thread.</summary>
    public static void Start()
    {
        _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Poll();
        _timer.Start();
    }

    private static void Poll()
    {
        if (Paused) return;
        string? text;
        try { text = System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : null; }
        catch { return; } // clipboard busy
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLen || text == _last) return;
        _last = text;
        lock (Lock)
        {
            var items = Items();
            var existing = items.FirstOrDefault(i => i.Text == text);
            if (existing != null) { items.Remove(existing); existing.TimeUtc = DateTime.UtcNow; items.Insert(0, existing); }
            else items.Insert(0, new ClipEntry { Text = text });
            while (items.Count > Max)
            {
                var drop = items.FindLastIndex(i => !i.Pinned);
                if (drop < 0) break;
                items.RemoveAt(drop);
            }
            Save();
        }
    }

    public static List<ClipEntry> All() { lock (Lock) return Items().ToList(); }
    public static void Remove(string id) { lock (Lock) { Items().RemoveAll(i => i.Id == id); Save(); } }
    public static void TogglePin(string id) { lock (Lock) { var i = Items().FirstOrDefault(x => x.Id == id); if (i != null) { i.Pinned = !i.Pinned; Save(); } } }
    public static void ClearUnpinned() { lock (Lock) { Items().RemoveAll(i => !i.Pinned); Save(); } }
}
