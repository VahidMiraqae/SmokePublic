using AShort.Notes;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

[ApiController]
public class NotesController : ControllerBase
{
    private readonly NotesStore _store;

    public NotesController(NotesStore store) => _store = store;

    [HttpGet("/api/notes")]
    public IActionResult List() => Ok(new { notes = _store.GetAll() });

    [HttpPost("/api/notes")]
    public IActionResult Add([FromBody] Note input)
    {
        _store.Upsert(null, input);
        return Ok(new { notes = _store.GetAll() });
    }

    [HttpPut("/api/notes/{id}")]
    public IActionResult Update(string id, [FromBody] Note input)
    {
        if (_store.Upsert(id, input) == null)
            return NotFound(new { error = new { code = "ERR_NOT_FOUND", message = "Note not found. It may have been deleted." } });
        return Ok(new { notes = _store.GetAll() });
    }

    [HttpDelete("/api/notes/{id}")]
    public IActionResult Remove(string id)
    {
        _store.Delete(id);
        return Ok(new { notes = _store.GetAll() });
    }
}
