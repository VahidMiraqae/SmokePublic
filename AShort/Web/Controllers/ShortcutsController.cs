using AShort.Shortcuts;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public sealed record ShortcutRequest(string? Name, string? Kind, string? Target, string? Args, string? Color);

/// <summary>Launcher buttons: list, add, edit, delete and run.</summary>
[ApiController]
public class ShortcutsController : ControllerBase
{
    private readonly ShortcutStore _store;

    public ShortcutsController(ShortcutStore store) => _store = store;

    [HttpGet("/api/shortcuts")]
    public IActionResult List() => Ok(new { shortcuts = _store.GetAll() });

    [HttpPost("/api/shortcuts")]
    public IActionResult Add([FromBody] ShortcutRequest request) =>
        Guard(() => { _store.Add(ToShortcut(request)); return new { shortcuts = _store.GetAll() }; });

    [HttpPut("/api/shortcuts/{id}")]
    public IActionResult Update(string id, [FromBody] ShortcutRequest request) =>
        Guard(() => { _store.Update(id, ToShortcut(request)); return new { shortcuts = _store.GetAll() }; });

    [HttpDelete("/api/shortcuts/{id}")]
    public IActionResult Remove(string id) =>
        Guard(() => { _store.Remove(id); return new { shortcuts = _store.GetAll() }; });

    [HttpPost("/api/shortcuts/{id}/run")]
    public IActionResult Run(string id) =>
        Guard(() => { _store.Run(id); return new { ok = true }; });

    private static AShort.Shortcuts.Shortcut ToShortcut(ShortcutRequest r) => new()
    {
        Name = r.Name ?? string.Empty,
        Kind = r.Kind ?? "open",
        Target = r.Target ?? string.Empty,
        Args = r.Args ?? string.Empty,
        Color = r.Color ?? string.Empty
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
