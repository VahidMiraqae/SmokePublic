using Smoke.Shortcuts;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

public sealed record ShortcutRequest(string? Name, string? Kind, string? Target, string? Args, string? Color, string? Folder);

public sealed record FolderRequest(string? Name);

/// <summary>Launcher buttons: list, add, edit, delete and run.</summary>
[ApiController]
public class ShortcutsController : ControllerBase
{
    private readonly ShortcutStore _store;

    public ShortcutsController(ShortcutStore store) => _store = store;

    [HttpGet("/api/shortcuts")]
    public IActionResult List() => Ok(Snapshot());

    [HttpPost("/api/shortcuts")]
    public IActionResult Add([FromBody] ShortcutRequest request) =>
        Guard(() => { _store.Add(ToShortcut(request)); return Snapshot(); });

    [HttpPut("/api/shortcuts/{id}")]
    public IActionResult Update(string id, [FromBody] ShortcutRequest request) =>
        Guard(() => { _store.Update(id, ToShortcut(request)); return Snapshot(); });

    [HttpDelete("/api/shortcuts/{id}")]
    public IActionResult Remove(string id) =>
        Guard(() => { _store.Remove(id); return Snapshot(); });

    [HttpPost("/api/shortcuts/folders")]
    public IActionResult AddFolder([FromBody] FolderRequest request) =>
        Guard(() => { _store.AddFolder(request.Name ?? string.Empty); return Snapshot(); });

    [HttpDelete("/api/shortcuts/folders")]
    public IActionResult RemoveFolder([FromQuery] string? name) =>
        Guard(() => { _store.RemoveFolder(name ?? string.Empty); return Snapshot(); });

    [HttpPost("/api/shortcuts/{id}/run")]
    public IActionResult Run(string id) =>
        Guard(() => { _store.Run(id); return new { ok = true }; });

    private object Snapshot() => new { shortcuts = _store.GetAll(), folders = _store.GetFolders() };

    private static Smoke.Shortcuts.Shortcut ToShortcut(ShortcutRequest r) => new()
    {
        Name = r.Name ?? string.Empty,
        Kind = r.Kind ?? "open",
        Target = r.Target ?? string.Empty,
        Args = r.Args ?? string.Empty,
        Color = r.Color ?? string.Empty,
        Folder = r.Folder ?? string.Empty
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
