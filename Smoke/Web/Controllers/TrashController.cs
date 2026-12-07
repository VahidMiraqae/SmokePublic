using System.Text.Json;
using Smoke.Data;
using Smoke.Notes;
using Smoke.Shortcuts;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

public sealed record TrashAddItem(string? Kind, string? Label, JsonElement Item);
public sealed record TrashAddRequest(List<TrashAddItem>? Entries);

/// <summary>
/// The Trash. Notes, shortcuts and secrets are moved here by their own stores and restored here. Snippets and todos
/// live in the page data, so their pages send them here, and their pages restore them. Bank cards do the same.
/// </summary>
[ApiController]
public class TrashController : ControllerBase
{
    private readonly NotesStore _notes;
    private readonly ShortcutStore _shortcuts;

    public TrashController(NotesStore notes, ShortcutStore shortcuts)
    {
        _notes = notes;
        _shortcuts = shortcuts;
    }

    [HttpGet("/api/trash")]
    public IActionResult List() => Ok(Current());

    [HttpPost("/api/trash")]
    public IActionResult Add([FromBody] TrashAddRequest request) => Guard(() =>
    {
        var entries = request.Entries ?? new();
        if (entries.Count == 0) throw new InvalidOperationException("Nothing to move to the trash.");
        foreach (var e in entries)
        {
            if (e.Kind is not ("snippet" or "todo" or "bankCard")) throw new InvalidOperationException("Only snippets, todos and bank cards are sent to the trash from their pages.");
            if (e.Item.ValueKind == JsonValueKind.Undefined) throw new InvalidOperationException("Item is required.");
        }
        TrashStore.AddMany(entries.Select(e => (e.Kind!, e.Label ?? string.Empty, e.Item)));
        return Current();
    });

    [HttpPost("/api/trash/{id}/restore")]
    public IActionResult Restore(string id) => Guard(() =>
    {
        var entry = TrashStore.Find(id) ?? throw new InvalidOperationException("That item is no longer in the trash.");
        switch (entry.Kind)
        {
            case "note": _notes.Restore(Deserialize<Note>(entry)); break;
            case "shortcut": _shortcuts.Restore(Deserialize<Smoke.Shortcuts.Shortcut>(entry)); break;
            case "secret": VaultStore.Restore(Deserialize<VaultEntry>(entry)); break;
            default: throw new InvalidOperationException("This item is restored from the page it came from.");
        }
        TrashStore.Remove(id);
        return Current();
    });

    [HttpDelete("/api/trash/{id}")]
    public IActionResult Remove(string id) => Guard(() => { TrashStore.Remove(id); return Current(); });

    [HttpDelete("/api/trash")]
    public IActionResult EmptyTrash() => Guard(() => { TrashStore.Clear(); return Current(); });

    private static T Deserialize<T>(TrashEntry entry) =>
        entry.Item.Deserialize<T>() ?? throw new InvalidOperationException("The saved item is damaged and cannot be restored.");

    private static object Current() => new
    {
        items = TrashStore.All().Select(e => new
        {
            e.Id,
            e.Kind,
            e.Label,
            e.DeletedUtc,
            // Secrets stay encrypted in the trash and are not sent to the page.
            Item = e.Kind == "secret" ? (object?)null : e.Item,
        }),
    };

    private IActionResult Guard(Func<object> action)
    {
        try { return Ok(action()); }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }
}
