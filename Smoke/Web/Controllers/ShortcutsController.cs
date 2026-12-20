using Smoke.Shortcuts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Smoke.Web.Controllers;

public sealed record ShortcutRequest(string? Name, string? Kind, string? Target, string? Args, string? Color, string? Folder, string? Prompt);

/// <summary>The value typed into a shortcut's prompt. Missing or empty means nothing was typed.</summary>
public sealed record ShortcutRunRequest(string? Input);

public sealed record FolderRequest(string? Name);

/// <summary>Launcher buttons: list, add, edit, delete and run.</summary>
[ApiController]
public class ShortcutsController : ControllerBase
{
    private readonly ShortcutStore _store;
    private readonly Smoke.Peers.ShareItFeature _shareit;

    public ShortcutsController(ShortcutStore store, Smoke.Peers.ShareItFeature shareit)
    {
        _store = store;
        _shareit = shareit;
    }

    [HttpGet("/api/shortcuts")]
    public IActionResult List() => Ok(Snapshot());

    [HttpPost("/api/shortcuts")]
    public IActionResult Add([FromBody] ShortcutRequest request) =>
        Guard(() => { _store.Add(ToShortcut(request)); return Snapshot(); });

    [HttpPut("/api/shortcuts/{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] ShortcutRequest request)
    {
        var result = Guard(() =>
        {
            _store.Update(id, ToShortcut(request));
            return (object?)Snapshot();
        });
        if (result is OkObjectResult)
        {
            // A shortcut that came from another machine carries its change back for that machine's owner to confirm.
            var shortcut = _store.GetAll().FirstOrDefault(s => s.Id == id);
            if (shortcut is { SharedFromId.Length: > 0 })
            {
                try { await _shareit.ProposeEditAsync(shortcut.SharedFromId, "shortcuts", id); }
                catch (Exception ex) when (ex is not OperationCanceledException) { Smoke.Services.ErrorLog.Write("ShareIt change", ex); }
            }
        }
        return result;
    }

    [HttpDelete("/api/shortcuts/{id}")]
    public IActionResult Remove(string id) =>
        Guard(() => { _store.Remove(id); return Snapshot(); });

    [HttpPost("/api/shortcuts/folders")]
    public IActionResult AddFolder([FromBody] FolderRequest request) =>
        Guard(() => { _store.AddFolder(request.Name ?? string.Empty); return Snapshot(); });

    [HttpDelete("/api/shortcuts/folders")]
    public IActionResult RemoveFolder([FromQuery] string? name) =>
        Guard(() => { _store.RemoveFolder(name ?? string.Empty); return Snapshot(); });

    /// <summary>
    /// Launches a shortcut. A shortcut that asks a question is run with the answer in <c>input</c>; the others are
    /// run with no body at all, which is why the body is allowed to be empty.
    /// </summary>
    [HttpPost("/api/shortcuts/{id}/run")]
    public IActionResult Run(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ShortcutRunRequest? request) =>
        Guard(() => { _store.Run(id, request?.Input); return new { ok = true }; });

    private object Snapshot() => new { shortcuts = _store.GetAll(), folders = _store.GetFolders() };

    private static Smoke.Shortcuts.Shortcut ToShortcut(ShortcutRequest r) => new()
    {
        Name = r.Name ?? string.Empty,
        Kind = r.Kind ?? "open",
        Target = r.Target ?? string.Empty,
        Args = r.Args ?? string.Empty,
        Color = r.Color ?? string.Empty,
        Folder = r.Folder ?? string.Empty,
        Prompt = r.Prompt ?? string.Empty
    };

    private IActionResult Guard(Func<object> action)
    {
        try
        {
            return Ok(action());
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }
    }
}
