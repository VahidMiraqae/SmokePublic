using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Smoke.Data;

internal static class AppDir
{
    /// <summary>Local data folder of the active workspace (%LocalAppData%\Smoke for the Default workspace).</summary>
    public static string Root => DataWorkspaces.LocalRoot;
}

/// <summary>Generic per-key JSON documents (todos, timers, clocks, saved requests, ...) under %LocalAppData%\Smoke\data.</summary>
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

    /// <summary>Deletes the stored value. Does nothing when the key is absent.</summary>
    public static void Remove(string key)
    {
        lock (Lock)
        {
            var path = PathFor(key);
            RefuseIfUnreadable(key, path);
            if (File.Exists(path)) File.Delete(path);
            Map().Remove(NameFor(key));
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

    /// <summary>
    /// Creates the entry with this name, or updates the one that already has it. A section that keeps its
    /// own secret in the Vault uses this so pressing its button twice never leaves two entries of that name.
    /// </summary>
    public static void UpsertByName(string name, string username, string url, string notes, string? secret)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name is required.");
        lock (Lock)
            Upsert(Items().FirstOrDefault(i => string.Equals(i.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))?.Id,
                name, username, url, notes, secret);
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

    public static (string? Username, string? Secret, string? Url)? RevealByName(string name)
    {
        string? id, user, url;
        lock (Lock)
        {
            var item = Items().FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            if (item == null) return null;
            id = item.Id; user = item.Username; url = item.Url;
        }
        return (user, Reveal(id), url);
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

/// <summary>Text clipboard history, captured on WM_CLIPBOARDUPDATE by a hidden message-only window started in App. Newest first.</summary>
public static class ClipboardHistory
{
    // Password managers set this format on what they copy, and so does Smoke's Vault copy. Content with it is never kept.
    private const string ExcludeFormat = "ExcludeClipboardContentFromMonitorProcessing";
    private const int WmClipboardUpdate = 0x031D;
    private const uint CfUnicodeText = 13;
    // Largest allocation a copy of MaxLen characters can need (with NUL and some allocator padding). Larger ones are dropped unread.
    private const int OversizeBytes = (ClipboardRules.MaxLen + 1) * 2 + 64;
    // Compact the log after this many appended records (it is also compacted on load when it has grown well past the live history).
    private const int CompactEvery = 1000;
    private static readonly string FilePath = Path.Combine(AppDir.Root, "clipboard.log");
    private static readonly string LegacyPath = Path.Combine(AppDir.Root, "clipboard.json");
    private static readonly object Lock = new();
    private static ClipboardState? _state;
    private static int _appended;
    private static System.Windows.Interop.HwndSource? _listener;

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string name);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetClipboardData(uint format);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern nuint GlobalSize(IntPtr hMem);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr hMem);

    public static bool Paused
    {
        get { lock (Lock) return State().Paused; }
        set { lock (Lock) { State().Paused = value; Persist(() => ClipboardRules.AppendPaused(FilePath, value)); } }
    }

    // Throws if the file cannot be read right now. Nothing is saved then, so the file is not overwritten.
    // Throws if the file cannot be read right now. Nothing is saved then, so the file is not overwritten.
    private static ClipboardState State() => _state ??= ClipboardRules.Load(FilePath, LegacyPath);

    // Appends one record to the log (called under Lock, after the in-memory change).
    private static void Persist(Action append)
    {
        append();
        if (++_appended < CompactEvery) return;
        _appended = 0;
        ClipboardRules.Compact(FilePath, State());
    }

    /// <summary>Call on the UI thread. Listens for clipboard changes on a hidden message-only window (HWND_MESSAGE).</summary>
    public static void Start()
    {
        _listener = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("SmokeClipboardListener") { ParentWindow = new IntPtr(-3) });
        _listener.AddHook(OnListenerMessage);
        AddClipboardFormatListener(_listener.Handle);
        try { Expire(); } catch (IOException) { } // file busy: the next copy expires it
    }

    private static IntPtr OnListenerMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmClipboardUpdate) return IntPtr.Zero;
        handled = true;
        try { Expire(); Capture(); } catch (IOException) { } // file busy: the next copy saves it
        return IntPtr.Zero;
    }

    // Reads the copied text after a change and keeps it. Runs on the UI thread.
    private static void Capture(int attempt = 1)
    {
        if (Paused) return; // copies made while paused are never read or kept
        string? text;
        try { text = ReadClipboardText(); }
        catch (System.Runtime.InteropServices.COMException)
        {
            if (attempt < 10) RetryCapture(attempt + 1); // clipboard busy
            return;
        }
        if (string.IsNullOrWhiteSpace(text) || text.Length > ClipboardRules.MaxLen) return;
        lock (Lock)
        {
            var entry = ClipboardRules.Add(State().Items, text, DateTime.UtcNow);
            Persist(() => ClipboardRules.AppendTop(FilePath, entry));
        }
    }

    private static async void RetryCapture(int attempt)
    {
        await System.Threading.Tasks.Task.Delay(50);
        try { Capture(attempt); } catch (IOException) { } // file busy: the next copy saves it
    }

    /// <summary>
    /// Reads the Unicode text on the clipboard. The size is checked (GlobalSize) before any text is copied, so an oversize
    /// copy is dropped without reading it. Returns null for no text, an excluded copy, or a copy over the limit.
    /// Throws COMException when the clipboard is busy.
    /// </summary>
    private static string? ReadClipboardText()
    {
        if (!OpenClipboard(IntPtr.Zero)) throw new System.Runtime.InteropServices.COMException("Clipboard busy.");
        try
        {
            if (IsClipboardFormatAvailable(RegisterClipboardFormat(ExcludeFormat))) return null;
            if (IsClipboardFormatAvailable(CfUnicodeText)) return ReadUnicodeUpToLimit();
        }
        finally { CloseClipboard(); }
        // No Unicode text (plain CF_TEXT or an OLE-only copy): WPF reads it, then the length check in Capture applies.
        return System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : null;
    }

    // Called with the clipboard open.
    private static string? ReadUnicodeUpToLimit()
    {
        var handle = GetClipboardData(CfUnicodeText);
        if (handle == IntPtr.Zero) throw new System.Runtime.InteropServices.COMException("Clipboard busy.");
        var bytes = GlobalSize(handle);
        if (bytes > OversizeBytes) return null;
        var ptr = GlobalLock(handle);
        if (ptr == IntPtr.Zero) return null;
        try
        {
            // Read at most MaxLen + 1 characters and never past the allocation; a text that is still unterminated there is too long.
            var chars = (int)Math.Min((ulong)bytes / 2, (ulong)ClipboardRules.MaxLen + 1);
            var raw = System.Runtime.InteropServices.Marshal.PtrToStringUni(ptr, chars) ?? string.Empty;
            var end = raw.IndexOf('\0');
            var text = end < 0 ? raw : raw[..end];
            return text.Length > ClipboardRules.MaxLen ? null : text;
        }
        finally { GlobalUnlock(ptr); }
    }

    // Removes unpinned entries that are too old. Logs a removal for each one.
    private static void Expire()
    {
        lock (Lock)
        {
            foreach (var id in ClipboardRules.RemoveExpired(State().Items, DateTime.UtcNow))
                Persist(() => ClipboardRules.AppendDelete(FilePath, id));
        }
    }

    public static List<ClipEntry> All() { Expire(); lock (Lock) return State().Items.ToList(); }

    public static void Remove(string id)
    {
        lock (Lock)
        {
            if (State().Items.RemoveAll(i => i.Id == id) > 0) Persist(() => ClipboardRules.AppendDelete(FilePath, id));
        }
    }

    public static void TogglePin(string id)
    {
        lock (Lock)
        {
            var i = State().Items.FirstOrDefault(x => x.Id == id);
            if (i == null) return;
            i.Pinned = !i.Pinned;
            Persist(() => ClipboardRules.AppendPin(FilePath, id, i.Pinned));
        }
    }

    public static void ClearUnpinned()
    {
        lock (Lock)
        {
            var ids = State().Items.Where(i => !i.Pinned).Select(i => i.Id).ToList();
            State().Items.RemoveAll(i => !i.Pinned);
            foreach (var id in ids) Persist(() => ClipboardRules.AppendDelete(FilePath, id));
        }
    }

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
