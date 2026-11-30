using System.IO;
using AShort.Share;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public sealed record ShareCreateRequest(string? Name);
public sealed record ShareRenameRequest(string? Name);
public sealed record ShareServerRequest(bool On);
public sealed record ShareFolderRequest(string? Id, string? Path, string? Name);
public sealed record ShareItemRenameRequest(string? Id, string? Path, string? Name);

/// <summary>
/// LAN file sharing, as used by the Share page. These routes are loopback-only like the rest of
/// the AShort API; visitors on the network talk to ShareServer on port 5254 instead.
/// </summary>
[ApiController]
public class ShareController : ControllerBase
{
    private readonly ShareStore _store;
    private readonly ShareServer _server;

    public ShareController(ShareStore store, ShareServer server)
    {
        _store = store;
        _server = server;
    }

    [HttpGet("/api/share/state")]
    public IActionResult State() => Guard(() => Current());

    /// <summary>Turns the LAN listener on or off. It is off unless the user (or a new share) turns it on.</summary>
    [HttpPost("/api/share/server")]
    public async Task<IActionResult> SetServer([FromBody] ShareServerRequest request) => await GuardAsync(async () =>
    {
        _store.ServerOn = request.On;
        if (request.On) await _server.StartAsync();
        else await _server.StopAsync();
        return Current();
    });

    [HttpPost("/api/share/shares")]
    public async Task<IActionResult> Create([FromBody] ShareCreateRequest request) => await GuardAsync(async () =>
    {
        var share = _store.Create(request.Name);
        // Creating a share means the user wants the link to work, so the listener comes with it.
        if (!_server.IsRunning && !_store.ServerOn)
        {
            _store.ServerOn = true;
            await _server.StartAsync();
        }
        return new { share = Describe(share) };
    });

    [HttpPut("/api/share/shares/{id}")]
    public IActionResult Rename(string id, [FromBody] ShareRenameRequest request) => Guard(() =>
    {
        _store.Rename(id, request.Name);
        return new { share = Describe(_store.Find(id)!) };
    });

    /// <summary>Removes a share and its uploaded files. Uploads are copies, so this deletes for good.</summary>
    [HttpDelete("/api/share/shares/{id}")]
    public IActionResult Delete(string id) => Guard(() =>
    {
        _store.Delete(id);
        return Current();
    });

    [HttpGet("/api/share/tree")]
    public IActionResult Tree([FromQuery] string id, [FromQuery] string? path) => Guard(() =>
        new { path = path ?? string.Empty, entries = _store.List(id, path) });

    [HttpPost("/api/share/mkdir")]
    public IActionResult Mkdir([FromBody] ShareFolderRequest request) => Guard(() =>
        new { path = _store.CreateFolder(request.Id ?? string.Empty, request.Path, request.Name) });

    [HttpPost("/api/share/rename")]
    public IActionResult RenameItem([FromBody] ShareItemRenameRequest request) => Guard(() =>
        new { path = _store.RenameItem(request.Id ?? string.Empty, request.Path, request.Name) });

    [HttpDelete("/api/share/item")]
    public IActionResult DeleteItem([FromQuery] string id, [FromQuery] string? path) => Guard(() =>
    {
        _store.DeleteItem(id, path);
        return new { path, };
    });

    /// <summary>
    /// Saves uploaded files. `path` is the target folder inside the share; `folder` entries (one per
    /// file, same order) carry the folder the browser picked, so a whole folder tree arrives at once.
    /// </summary>
    [DisableRequestSizeLimit]
    [RequestFormLimits(MultipartBodyLengthLimit = long.MaxValue)]
    [HttpPost("/api/share/upload")]
    public async Task<IActionResult> Upload([FromQuery] string id, [FromQuery] string? path) => await GuardAsync(async () =>
    {
        var files = Request.Form.Files;
        if (files.Count == 0) throw new InvalidOperationException("Nothing to upload.");

        // The browser sends only file names, so the folder each file sits in comes as a `folder` value
        // (its relative path, same order as the files). That folder is relative to the target `path`.
        var folders = Request.Form["folder"];
        var saved = new List<string>(files.Count);
        var errors = new List<object>();
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var folder = i < folders.Count ? folders[i] : null;
            var relativeDir = ShareStore.UploadFolder(path, folder);
            try
            {
                await using var content = file.OpenReadStream();
                saved.Add(await _store.SaveUploadAsync(id, relativeDir, Path.GetFileName(file.FileName), content));
            }
            catch (Exception ex)
            {
                // One bad name should not stop the rest of the batch; the page reports each failure.
                errors.Add(new { index = i, name = file.FileName, message = ex.Message });
            }
        }
        return new { saved, errors, };
    });

    /// <summary>Opens or downloads one file of a share. `inline` is honoured only for formats that are safe to show.</summary>
    [HttpGet("/api/share/file")]
    public IActionResult DownloadFile([FromQuery] string id, [FromQuery] string? path, [FromQuery] bool inline = false)
    {
        try
        {
            var full = ItemPath(id, path);
            if (!System.IO.File.Exists(full)) throw new InvalidOperationException("File not found.");
            var type = ShareServer.ContentTypeFor(full);
            var show = inline && ShareServer.IsSafeInline(type, Path.GetExtension(full));
            Response.Headers["Content-Disposition"] = ShareServer.Disposition(show ? "inline" : "attachment", Path.GetFileName(full));
            return PhysicalFile(full, type, enableRangeProcessing: true);
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    /// <summary>Downloads a folder of a share as a zip.</summary>
    [HttpGet("/api/share/zip")]
    public async Task<IActionResult> DownloadFolder([FromQuery] string id, [FromQuery] string? path)
    {
        string full;
        try
        {
            full = ItemPath(id, path);
            if (!Directory.Exists(full)) throw new InvalidOperationException("Folder not found.");
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }

        var name = Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar));
        try
        {
            await ShareServer.SendFolderZipAsync(Response, full, ShareServer.ZipName(name));
            return new EmptyResult();
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    /// <summary>Full path of an item in an existing share, for the owner's own downloads.</summary>
    private string ItemPath(string id, string? path)
    {
        _ = _store.Find(id) ?? throw new InvalidOperationException("Unknown share.");
        return _store.Resolve(id, path);
    }

    // --- helpers ----------------------------------------------------------------

    private object Current()
    {
        var addresses = ShareServer.LanAddresses();
        return new
        {
            on = _store.ServerOn,
            running = _server.IsRunning,
            port = ShareServer.Port,
            error = _server.LastError,
            addresses,
            links = addresses.Select(a => $"http://{a}:{ShareServer.Port}").ToList(),
            localUrl = $"http://127.0.0.1:{ShareServer.Port}",
            shares = _store.List().Select(Describe).ToList(),
        };
    }

    // Size and count per share root. Reused for a short time, and dropped when the root folder's last-write time changes.
    private static readonly TimeSpan DescribeCacheTtl = TimeSpan.FromSeconds(30);
    private static readonly Dictionary<string, (DateTime At, DateTime RootWriteUtc, long Bytes, int Files)> DescribeCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object DescribeCacheLock = new();

    private object Describe(ShareRecord share)
    {
        long bytes = 0;
        int files = 0;
        try
        {
            var root = _store.RootFor(share.Id);
            (bytes, files) = SizeOf(root);
        }
        catch { }

        return new
        {
            share.Id,
            share.Name,
            share.CreatedUtc,
            files,
            bytes,
            path = $"/s/{share.Id}/",
            links = ShareServer.LanAddresses().Select(a => $"http://{a}:{ShareServer.Port}/s/{share.Id}/").ToList(),
        };
    }

    private static (long Bytes, int Files) SizeOf(string root)
    {
        if (!Directory.Exists(root)) return (0, 0);

        var now = DateTime.UtcNow;
        var writeUtc = Directory.GetLastWriteTimeUtc(root);
        lock (DescribeCacheLock)
        {
            if (DescribeCache.TryGetValue(root, out var hit) && now - hit.At < DescribeCacheTtl && hit.RootWriteUtc == writeUtc)
                return (hit.Bytes, hit.Files);
        }

        long bytes = 0;
        int files = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                try { bytes += new FileInfo(f).Length; files++; } catch { }
            }
        }
        catch { }

        lock (DescribeCacheLock)
        {
            DescribeCache[root] = (now, writeUtc, bytes, files);
        }
        return (bytes, files);
    }

    /// <summary>Runs an action, turning its error into the shape the UI already reports.</summary>
    private IActionResult Guard(Func<object> action)
    {
        try { return Ok(action()); }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    private async Task<IActionResult> GuardAsync(Func<Task<object>> action)
    {
        try { return Ok(await action()); }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }
}
