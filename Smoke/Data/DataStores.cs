using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Smoke.Data;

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
    // Files that All() could not read. Writes to them are refused, so an in-memory copy that never saw the file cannot replace it.
    // Kept until the process restarts, because a later read would not tell whether a page that loaded without the file is still open.
    private static readonly HashSet<string> Unreadable = new(StringComparer.OrdinalIgnoreCase);

    // In-memory copy of every readable file, keyed by file name without extension. Loaded once; writes keep it current.
    private sealed record Entry(string Text, string Tag, JsonElement Value);
    private static Dictionary<string, Entry>? _map;

    private static string NameFor(string key)
    {
        var safe = new string(key.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray());
        if (safe.Length == 0 || safe.Length > 100) throw new ArgumentException("Invalid key.");
        return safe;
    }

    private static string PathFor(string key) => Path.Combine(Dir, NameFor(key) + ".json");

    public static Dictionary<string, JsonElement> All()
    {
        lock (Lock)
            return Map().ToDictionary(kv => kv.Key, kv => kv.Value.Value);
    }

    /// <summary>Reads every file once. Unparseable files are set aside; unreadable ones are marked so writes to them are refused.</summary>
    private static Dictionary<string, Entry> Map()
    {
        if (_map is not null) return _map;
        var map = new Dictionary<string, Entry>();
        if (Directory.Exists(Dir))
        {
            foreach (var f in Directory.GetFiles(Dir, "*.json"))
            {
                try
                {
                    var text = File.ReadAllText(f);
                    map[Path.GetFileNameWithoutExtension(f)] = new Entry(text, Tag(text), Parse(text));
                }
                catch (JsonException) { JsonFile.SetAside(f); }
                catch { Unreadable.Add(Path.GetFullPath(f)); } // locked or unreadable right now
            }
        }
        _map = map;
        return map;
    }

    /// <summary>Keeps the in-memory copy in step with a file just written. Text that does not parse is dropped, so Get reads the file as before.</summary>
    private static void Remember(string key, string text)
    {
        var name = NameFor(key);
        try { Map()[name] = new Entry(text, Tag(text), Parse(text)); }
        catch (JsonException) { Map().Remove(name); }
    }

    /// <summary>Stores the value and returns its version tag.</summary>
    public static string Put(string key, JsonElement value)
    {
        lock (Lock)
        {
            var path = PathFor(key);
            RefuseIfUnreadable(key, path);
            var text = value.GetRawText();
            JsonFile.WriteAtomic(path, text);
            Remember(key, text);
            return Tag(text);
        }
    }

    /// <summary>Returns the stored value (null when absent) and a version tag that changes whenever the stored text changes.</summary>
    public static (JsonElement Value, string Tag) Get(string key)
    {
        lock (Lock)
        {
            if (Map().TryGetValue(NameFor(key), out var hit)) return (hit.Value, hit.Tag);
            var path = PathFor(key);
            var text = File.Exists(path) ? File.ReadAllText(path) : null;
            if (text is null) return (Parse(null), Tag(null));
            try { return (Parse(text), Tag(text)); }
            catch (JsonException) { JsonFile.SetAside(path); return (Parse(null), Tag(null)); }
        }
    }

    /// <summary>Writes only if the stored text still has the version the caller read, and returns the new version tag. Otherwise throws <see cref="KvConflictException"/>.</summary>
    public static string PutIfMatch(string key, JsonElement value, string tag)
    {
        lock (Lock)
        {
            var path = PathFor(key);
            RefuseIfUnreadable(key, path);
            var current = File.Exists(path) ? File.ReadAllText(path) : null;
            if (!string.Equals(Tag(current), tag, StringComparison.OrdinalIgnoreCase)) throw new KvConflictException();
            var text = value.GetRawText();
            JsonFile.WriteAtomic(path, text);
            Remember(key, text);
            return Tag(text);
        }
    }

    /// <summary>Read-modify-write under the store lock. The callback gets the stored text (null when absent) and returns the new text, or null to leave the file unchanged.</summary>
    public static void Update(string key, Func<string?, string?> change)
    {
        lock (Lock)
        {
            var path = PathFor(key);
            RefuseIfUnreadable(key, path);
            var current = File.Exists(path) ? File.ReadAllText(path) : null;
            var next = change(current);
            if (next is not null)
            {
                JsonFile.WriteAtomic(path, next);
                Remember(key, next);
            }
        }
    }

    private static void RefuseIfUnreadable(string key, string path)
    {
        if (Unreadable.Contains(Path.GetFullPath(path)))
            throw new KvUnavailableException($"'{key}' could not be read when Smoke started, so it is not saved. Close any program that has the file open, then restart Smoke.");
    }

    private static string Tag(string? text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text ?? "")));

    private static JsonElement Parse(string? text)
    {
        using var doc = JsonDocument.Parse(text ?? "null");
        return doc.RootElement.Clone();
    }
}

public sealed class KvConflictException : Exception
{
    public KvConflictException() : base("The value was changed by another window. Reload and try again.") { }
}

/// <summary>A write was refused because the stored file could not be read when the store was loaded.</summary>
public sealed class KvUnavailableException : Exception
{
    public KvUnavailableException(string message) : base(message) { }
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
        _items = JsonFile.LoadOrDefault(FilePath, () => new List<NotificationEntry>());
        return _items;
    }

    private static void Save()
    {
        JsonFile.WriteAtomic(FilePath, JsonSerializer.Serialize(_items));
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
        _items = JsonFile.LoadOrDefault(FilePath, () => new List<VaultEntry>());
        return _items;
    }

    private static void Save()
    {
        JsonFile.WriteAtomic(FilePath, JsonSerializer.Serialize(_items));
    }

    /// <summary>Applies a change and saves it. If anything fails, the list goes back to its previous state, so memory never disagrees with the file.</summary>
    private static void Change(Action apply)
    {
        var before = Items().Select(Clone).ToList();
        try
        {
            apply();
            Save();
        }
        catch
        {
            var items = Items();
            items.Clear();
            items.AddRange(before);
            throw;
        }
    }

    private static VaultEntry Clone(VaultEntry e) =>
        new() { Id = e.Id, Name = e.Name, Username = e.Username, Url = e.Url, Notes = e.Notes, Protected = e.Protected };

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
            Change(() =>
            {
                var item = id == null ? null : Items().FirstOrDefault(i => i.Id == id);
                if (item == null)
                {
                    item = new VaultEntry { Id = Guid.NewGuid().ToString("N") };
                    Items().Add(item);
                }
                item.Name = name.Trim(); item.Username = username; item.Url = url; item.Notes = notes;
                if (!string.IsNullOrEmpty(secret)) item.Protected = Protect(secret);
            });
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

    /// <summary>Moves the secret to the trash. Its encrypted value is kept as it is.</summary>
    public static void Remove(string id)
    {
        lock (Lock)
        {
            var item = Items().FirstOrDefault(i => i.Id == id);
            if (item == null) return;
            var entry = TrashStore.Add("secret", item.Name, Clone(item));
            try { Change(() => Items().RemoveAll(i => i.Id == id)); }
            catch { TrashStore.Remove(entry.Id); throw; }
        }
    }

    /// <summary>Puts a deleted secret back, with its encrypted value. An entry whose id is already present is not added twice.</summary>
    public static void Restore(VaultEntry entry)
    {
        lock (Lock)
        {
            if (Items().Any(i => i.Id == entry.Id)) return;
            Change(() => Items().Add(entry));
        }
    }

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

/// <summary>Text clipboard history, captured by a UI-thread timer started in App. Newest first.</summary>
public static class ClipboardHistory
{
    // Password managers set this format on what they copy, and so does Smoke's Vault copy. Content with it is never kept.
    private const string ExcludeFormat = "ExcludeClipboardContentFromMonitorProcessing";
    private static readonly string FilePath = Path.Combine(AppDir.Root, "clipboard.json");
    private static readonly object Lock = new();
    private static ClipboardState? _state;
    private static uint _seq; // clipboard sequence number at the last check
    private static System.Windows.Threading.DispatcherTimer? _timer;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    public static bool Paused
    {
        get { lock (Lock) return State().Paused; }
        set { lock (Lock) { State().Paused = value; Save(); } }
    }

    // Throws if the file cannot be read right now. Nothing is saved then, so the file is not overwritten.
    private static ClipboardState State() => _state ??= ClipboardRules.Load(FilePath);

    private static void Save() => ClipboardRules.Save(FilePath, State());

    /// <summary>Call on the UI thread.</summary>
    public static void Start()
    {
        _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => { try { Expire(); Poll(); } catch (IOException) { } }; // file busy: try again on the next tick
        _timer.Start();
    }

    // Removes unpinned entries that are too old. Saves only when something was removed.
    private static void Expire()
    {
        lock (Lock)
        {
            if (ClipboardRules.RemoveExpired(State().Items, DateTime.UtcNow)) Save();
        }
    }

    private static void Poll()
    {
        // The sequence number changes on every copy, even of the same text. If it has not changed, nothing was copied.
        var seq = GetClipboardSequenceNumber();
        if (seq == _seq) return;
        if (Paused) { _seq = seq; return; } // copies made while paused are never read or kept
        string? text;
        try
        {
            text = System.Windows.Clipboard.ContainsData(ExcludeFormat) || !System.Windows.Clipboard.ContainsText()
                ? null
                : System.Windows.Clipboard.GetText();
        }
        catch { return; } // clipboard busy: try again on the next tick
        _seq = seq;
        if (string.IsNullOrWhiteSpace(text) || text.Length > ClipboardRules.MaxLen) return;
        lock (Lock)
        {
            ClipboardRules.Add(State().Items, text, DateTime.UtcNow);
            Save();
        }
    }

    public static List<ClipEntry> All() { lock (Lock) return State().Items.ToList(); }
    public static void Remove(string id) { lock (Lock) { State().Items.RemoveAll(i => i.Id == id); Save(); } }
    public static void TogglePin(string id) { lock (Lock) { var i = State().Items.FirstOrDefault(x => x.Id == id); if (i != null) { i.Pinned = !i.Pinned; Save(); } } }
    public static void ClearUnpinned() { lock (Lock) { State().Items.RemoveAll(i => !i.Pinned); Save(); } }

    /// <summary>
    /// Puts text on the clipboard without keeping it in Smoke's history or Windows clipboard history. The formats ask
    /// password managers and the cloud clipboard not to keep it, and the monitor above skips it. Can be called from any thread;
    /// each attempt runs on the UI dispatcher, and a busy clipboard is retried after a short async delay.
    /// </summary>
    public static async System.Threading.Tasks.Task CopyWithoutHistoryAsync(string text)
    {
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        for (var attempt = 1; ; attempt++)
        {
            try { await dispatcher.InvokeAsync(() => SetClipboard(text)); return; }
            catch (System.Runtime.InteropServices.COMException) when (attempt < 10) { await System.Threading.Tasks.Task.Delay(50); } // clipboard busy
        }
    }

    private static void SetClipboard(string text)
    {
        var data = new System.Windows.DataObject();
        data.SetText(text);
        data.SetData(ExcludeFormat, new MemoryStream(new byte[] { 0 }));
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
        System.Windows.Clipboard.SetDataObject(data, true);
    }
}
