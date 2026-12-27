using System.IO;
using System.Text.Json;
using Smoke.Data;
using Smoke.Notes;
using Smoke.Shortcuts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

public sealed record VaultRequest(string? Name, string? Username, string? Url, string? Notes, string? Secret);

/// <summary>One of this workspace's copies, named by the folder the snapshots list returned.</summary>
public sealed record RestoreRequest(string? Folder);

public sealed class BackupFile
{
    public int Version { get; set; } = 1;
    public Dictionary<string, JsonElement> Data { get; set; } = new();
    public List<Note> Notes { get; set; } = new();
    public List<Smoke.Shortcuts.Shortcut> Shortcuts { get; set; } = new();
}

/// <summary>Server-side persistence for app data that used to live in browser local storage, plus backup, notification history and the secrets vault.</summary>
[ApiController]
public class DataController : ControllerBase
{
    private readonly NotesStore _notes;
    private readonly ShortcutStore _shortcuts;

    public DataController(NotesStore notes, ShortcutStore shortcuts)
    {
        _notes = notes;
        _shortcuts = shortcuts;
    }

    /// <summary>
    /// Every stored value except the notes and shortcuts documents and the keys behind them. Those four have their own
    /// pages and their own endpoints (<c>/api/notes</c>, <c>/api/shortcuts</c>), which read them through the store
    /// objects that keep them in memory, so sending them here as well would only make every page load carry the notes
    /// twice - images included.
    /// </summary>
    [HttpGet("/api/data")]
    public IActionResult GetAll()
    {
        var all = KvStore.All();
        foreach (var key in all.Keys.Where(Smoke.Storage.RootDocuments.Owned).ToList()) all.Remove(key);
        return Ok(all);
    }

    [HttpGet("/api/data/{key}")]
    public IActionResult GetOne(string key)
    {
        try
        {
            var (value, tag) = KvStore.Get(key);
            Response.Headers["ETag"] = $"\"{tag}\"";
            return Ok(value);
        }
        catch (ArgumentException ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    [HttpPut("/api/data/{key}")]
    public IActionResult Put(string key, [FromBody] JsonElement value)
    {
        try
        {
            // With If-Match the write only succeeds if the stored value is still the one the caller read.
            var ifMatch = Request.Headers["If-Match"].ToString().Trim('"');
            var tag = ifMatch.Length == 0 ? KvStore.Put(key, value) : KvStore.PutIfMatch(key, value, ifMatch);
            Response.Headers["ETag"] = $"\"{tag}\"";
            return Ok(new { ok = true });
        }
        catch (ArgumentException ex) { return BadRequest(new { error = new { message = ex.Message } }); }
        catch (KvConflictException ex) { return StatusCode(412, new { error = new { message = ex.Message } }); }
        catch (KvUnavailableException ex) { return StatusCode(423, new { error = new { message = ex.Message } }); }
    }

    // --- backup ---
    // The notes and shortcuts are exported as their own lists, which is where their deletions and folder names live too,
    // so the stored keys holding the same documents are left out of the plain data map rather than written twice.
    [HttpGet("/api/backup/export")]
    public IActionResult Export()
    {
        var data = KvStore.All();
        foreach (var key in data.Keys.Where(Smoke.Storage.RootDocuments.Owned).ToList()) data.Remove(key);
        var file = new BackupFile { Data = data, Notes = _notes.GetAll().ToList(), Shortcuts = _shortcuts.GetAll().ToList() };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(file, new JsonSerializerOptions { WriteIndented = true });
        return File(bytes, "application/json", $"smoke-backup-{DateTime.Now:yyyyMMdd-HHmm}.json");
    }

    [HttpPost("/api/backup/import")]
    public IActionResult Import([FromBody] BackupFile file)
    {
        // The notes and shortcuts keys are not written from the data map: the two store objects below read what is in
        // the workspace, and their first save would write that old copy back over the keys, quietly losing the
        // deletions the backup carried.
        var written = 0;
        foreach (var (k, v) in file.Data.Where(pair => !Smoke.Storage.RootDocuments.Owned(pair.Key)))
        {
            KvStore.Put(k, v);
            written++;
        }
        var haveNotes = _notes.GetAll().Select(n => n.Id).ToHashSet();
        // A note another machine shared read-only cannot be written here, and one bad row must not stop the rest.
        var skippedNotes = 0;
        foreach (var n in file.Notes)
        {
            try { _notes.Upsert(haveNotes.Contains(n.Id) ? n.Id : null, n); }
            catch { skippedNotes++; }
        }
        var haveShortcuts = _shortcuts.GetAll().Select(s => s.Id).ToHashSet();
        var skipped = 0;
        foreach (var s in file.Shortcuts)
        {
            try
            {
                if (haveShortcuts.Contains(s.Id)) _shortcuts.Update(s.Id, s); else _shortcuts.Add(s);
            }
            catch { skipped++; }
        }
        return Ok(new { ok = true, keys = written, notes = file.Notes.Count - skippedNotes, shortcuts = file.Shortcuts.Count - skipped });
    }

    /// <summary>
    /// The workspace copies Smoke keeps by itself: where they are, the last one that finished, every copy still on
    /// disk, and the reason of the newest attempt that did not finish.
    /// </summary>
    [HttpGet("/api/backup/snapshots")]
    public IActionResult Snapshots()
    {
        var folder = Smoke.Storage.Snapshot.FolderFor(DataWorkspaces.LocalBasePath, DataWorkspaces.ActiveId);
        return Ok(new
        {
            folder,
            last = Smoke.Storage.Snapshot.LastRun(folder),
            failure = Smoke.Storage.Snapshot.LastFailure(folder),
            copies = Smoke.Storage.Snapshot.Copies(folder)
                .Select(c => new
                {
                    folder = c.Folder,
                    takenAtUtc = c.TakenAt,
                    bytes = c.Bytes,
                    files = c.Files,
                    unreadableFiles = c.UnreadableFiles,
                    unreadableDatabases = c.UnreadableDatabases,
                }),
        });
    }

    /// <summary>
    /// The background failures Smoke recorded for this workspace, newest first. They used to be a file nobody read.
    /// Local only: the entries quote paths and stack traces of this PC.
    /// </summary>
    [HttpGet("/api/backup/errors")]
    public IActionResult Errors(int take = 100)
    {
        if (!LanAccess.IsLoopback(HttpContext.Connection.RemoteIpAddress))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = new { message = "The error log is only read on this PC." } });
        return Ok(new { entries = Smoke.Services.ErrorLog.Read(Math.Clamp(take, 1, 500)) });
    }

    /// <summary>
    /// Arms a restore of one copy for the next start, then restarts Smoke: the copy replaces the databases the running
    /// app holds open, so it can only happen before they are opened. The folder is checked against the copies of the
    /// workspace in use, so no other path can be asked for.
    /// </summary>
    [HttpPost("/api/backup/restore")]
    public IActionResult Restore([FromBody] RestoreRequest r)
    {
        // The backup section can be shared on the LAN, but a restore throws away the data of the PC it runs on, so it
        // is the one endpoint of that section this machine can start for itself only.
        if (!LanAccess.IsLoopback(HttpContext.Connection.RemoteIpAddress))
            return StatusCode(StatusCodes.Status403Forbidden,
                new { error = new { message = "A restore can only be started from this PC." } });

        try
        {
            Smoke.Storage.PendingRestore.Arm(DataWorkspaces.ActiveId, r.Folder ?? string.Empty);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or JsonException
            or IOException or UnauthorizedAccessException)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }

        App.RestartSmoke();
        return Ok(new { restarting = true });
    }

    // --- notification history ---
    [HttpGet("/api/notifications")]
    public IActionResult Notifications() => Ok(new { items = NotificationLog.All() });

    [HttpDelete("/api/notifications/{id}")]
    public IActionResult RemoveNotification(string id) { NotificationLog.Remove(id); return Ok(new { items = NotificationLog.All() }); }

    [HttpDelete("/api/notifications")]
    public IActionResult ClearNotifications() { NotificationLog.Clear(); return Ok(new { items = NotificationLog.All() }); }

    // --- clipboard history ---
    private object ClipState() => new { items = ClipboardHistory.All().OrderByDescending(c => c.Pinned).ThenByDescending(c => c.TimeUtc), paused = ClipboardHistory.Paused };

    [HttpGet("/api/clipboard")]
    public IActionResult Clipboard() => Ok(ClipState());

    [HttpPost("/api/clipboard/{id}/pin")]
    public IActionResult ClipPin(string id) { ClipboardHistory.TogglePin(id); return Ok(ClipState()); }

    [HttpDelete("/api/clipboard/{id}")]
    public IActionResult ClipRemove(string id) { ClipboardHistory.Remove(id); return Ok(ClipState()); }

    [HttpDelete("/api/clipboard")]
    public IActionResult ClipClear() { ClipboardHistory.ClearUnpinned(); return Ok(ClipState()); }

    [HttpPost("/api/clipboard/paused/{paused:bool}")]
    public IActionResult ClipPause(bool paused) { ClipboardHistory.Paused = paused; return Ok(ClipState()); }

    // --- vault ---
    [HttpGet("/api/vault")]
    public IActionResult VaultList() => Ok(new { items = VaultStore.List() });

    [HttpPost("/api/vault")]
    public IActionResult VaultAdd([FromBody] VaultRequest r) => VaultSave(null, r);

    [HttpPut("/api/vault/{id}")]
    public IActionResult VaultUpdate(string id, [FromBody] VaultRequest r) => VaultSave(id, r);

    [HttpGet("/api/vault/{id}/secret")]
    public IActionResult VaultSecret(string id)
    {
        var s = VaultStore.Reveal(id);
        return s == null ? NotFound() : Ok(new { secret = s });
    }

    /// <summary>Copies the secret on this PC's clipboard, so the copy carries the formats that keep it out of clipboard history.</summary>
    [HttpPost("/api/vault/{id}/copy")]
    public async Task<IActionResult> VaultCopy(string id)
    {
        var s = VaultStore.Reveal(id);
        if (s == null) return NotFound();
        await ClipboardHistory.CopyWithoutHistoryAsync(s);
        return NoContent();
    }

    [HttpGet("/api/vault/by-name/{name}")]
    public IActionResult VaultByName(string name)
    {
        var r = VaultStore.RevealByName(name);
        return r == null ? NotFound() : Ok(new { username = r.Value.Username, secret = r.Value.Secret });
    }

    [HttpDelete("/api/vault/{id}")]
    public IActionResult VaultRemove(string id)
    {
        try
        {
            VaultStore.Remove(id);
            return Ok(new { items = VaultStore.List() });
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    private IActionResult VaultSave(string? id, VaultRequest r)
    {
        try
        {
            VaultStore.Upsert(id, r.Name ?? string.Empty, r.Username ?? string.Empty, r.Url ?? string.Empty, r.Notes ?? string.Empty, r.Secret);
            return Ok(new { items = VaultStore.List() });
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }
}
