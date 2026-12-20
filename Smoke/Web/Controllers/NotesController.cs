using Smoke.Notes;
using Smoke.Services;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

[ApiController]
public class NotesController : ControllerBase
{
    private readonly NotesStore _store;
    private readonly Smoke.Peers.ShareItFeature _shareit;

    public NotesController(NotesStore store, Smoke.Peers.ShareItFeature shareit)
    {
        _store = store;
        _shareit = shareit;
    }

    /// <summary>The list without image payloads: each note carries its image count, and images are fetched per note.</summary>
    [HttpGet("/api/notes")]
    public IActionResult List() => Ok(new { notes = _store.GetAll().Select(Summary).ToList() });

    [HttpGet("/api/notes/{id}")]
    public IActionResult Get(string id)
    {
        var note = _store.Find(id);
        if (note == null) return NotFoundNote();
        return Ok(new { note });
    }

    /// <summary>Serves one stored image (a data URL) as raw bytes, so the browser can cache it and no list carries base64.</summary>
    [HttpGet("/api/notes/{id}/images/{index:int}")]
    public IActionResult Image(string id, int index)
    {
        var note = _store.Find(id);
        if (note == null || index < 0 || index >= note.Images.Count) return NotFoundNote();
        if (!TryDecodeDataUrl(note.Images[index], out var mime, out var bytes)) return NotFound();
        // Only image types are served as images; anything else is sent as an opaque download so it cannot run in this origin.
        if (!mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) mime = "application/octet-stream";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(bytes, mime);
    }

    // Save returns only the changed note, with its images, so the editor and the list can merge it.
    [HttpPost("/api/notes")]
    public IActionResult Add([FromBody] Note input)
    {
        var note = _store.Upsert(null, input)!;
        return Ok(new { note });
    }

    [HttpPut("/api/notes/{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] Note input)
    {
        try
        {
            var note = _store.Upsert(id, input);
            if (note == null) return NotFoundNote();
            await ProposeIfSharedAsync(note);
            return Ok(new { note });
        }
        catch (InvalidOperationException ex) { return Conflict(new { error = new { message = ex.Message } }); }
    }

    /// <summary>
    /// A note that came from another machine carries its change back for that machine's owner to confirm. Best effort:
    /// when the owner is not online the note keeps the change and the ShareIt page shows the change as not sent.
    /// </summary>
    private async Task ProposeIfSharedAsync(Note note)
    {
        if (note.SharedFromId.Length == 0) return;
        try { await _shareit.ProposeEditAsync(note.SharedFromId, "notes", note.Id); }
        catch (Exception ex) when (ex is not OperationCanceledException) { ErrorLog.Write("ShareIt change", ex); }
    }

    [HttpDelete("/api/notes/{id}")]
    public IActionResult Remove(string id)
    {
        try
        {
            if (!_store.Delete(id)) return NotFoundNote();
            return Ok(new { id });
        }
        catch (InvalidOperationException ex) { return Conflict(new { error = new { message = ex.Message } }); }
    }

    private IActionResult NotFoundNote() =>
        NotFound(new { error = new { code = "ERR_NOT_FOUND", message = "Note not found. It may have been deleted." } });

    private static object Summary(Smoke.Notes.Note n) => new
    {
        n.Id, n.Title, n.Body, n.Pinned, n.UpdatedUtc,
        imageCount = n.Images.Count,
        readOnly = n.ReadOnly,
    };

    private static bool TryDecodeDataUrl(string dataUrl, out string mime, out byte[] bytes)
    {
        mime = "application/octet-stream";
        bytes = Array.Empty<byte>();
        var comma = dataUrl.IndexOf(',');
        if (!dataUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || comma < 0) return false;
        var header = dataUrl[5..comma];
        if (!header.EndsWith(";base64", StringComparison.OrdinalIgnoreCase)) return false;
        var type = header[..^";base64".Length];
        if (type.Length > 0) mime = type;
        try { bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]); }
        catch (FormatException) { return false; }
        return true;
    }
}
