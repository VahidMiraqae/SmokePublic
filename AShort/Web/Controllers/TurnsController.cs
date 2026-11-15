using System;
using AShort.Turns.Core;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public class PersonRequest
{
    public string Name { get; set; } = string.Empty;
}

public class TurnActionRequest
{
    public string? Note { get; set; }
}

[ApiController]
public class TurnsController : ControllerBase
{
    private readonly TurnsManager _turns;

    public TurnsController(TurnsManager turns) => _turns = turns;

    [HttpGet("/api/turns/state")]
    public IActionResult GetState() => Ok(new { state = _turns.GetView() });

    [HttpPost("/api/turns/people")]
    public IActionResult AddPerson([FromBody] PersonRequest request)
        => View(() => _turns.AddPerson(request.Name));

    [HttpDelete("/api/turns/people/{id}")]
    public IActionResult DeletePerson(string id)
        => View(() => _turns.DeletePerson(id));

    [HttpPost("/api/turns/rotations")]
    public IActionResult CreateRotation([FromBody] RotationInput input)
        => View(() => _turns.CreateRotation(input));

    [HttpPut("/api/turns/rotations/{id}")]
    public IActionResult UpdateRotation(string id, [FromBody] RotationInput input)
        => View(() => _turns.UpdateRotation(id, input));

    [HttpDelete("/api/turns/rotations/{id}")]
    public IActionResult DeleteRotation(string id)
        => View(() => _turns.DeleteRotation(id));

    [HttpPost("/api/turns/rotations/{id}/pause")]
    public IActionResult Pause(string id) => View(() => _turns.PauseRotation(id));

    [HttpPost("/api/turns/rotations/{id}/resume")]
    public IActionResult Resume(string id) => View(() => _turns.ResumeRotation(id));

    [HttpPost("/api/turns/rotations/{id}/done")]
    public IActionResult Done(string id, [FromBody] TurnActionRequest? request)
        => View(() => _turns.MarkDone(id, request?.Note));

    [HttpPost("/api/turns/rotations/{id}/skip")]
    public IActionResult Skip(string id, [FromBody] TurnActionRequest? request)
        => View(() => _turns.SkipTurn(id, request?.Note));

    [HttpGet("/api/turns/rotations/{id}/history")]
    public IActionResult History(string id, [FromQuery] int skip = 0, [FromQuery] int count = 20)
    {
        try
        {
            return Ok(new { history = _turns.GetHistory(id, Math.Max(0, skip), Math.Clamp(count, 1, 200)) });
        }
        catch (TurnsError e)
        {
            return Handle(e);
        }
    }

    private IActionResult View(Func<TurnsView> action)
    {
        try
        {
            return Ok(new { state = action() });
        }
        catch (TurnsError e)
        {
            return Handle(e);
        }
    }

    private static IActionResult Handle(TurnsError e)
    {
        var body = new { error = new { code = e.Code, message = e.Message } };
        return e.Status switch
        {
            404 => new NotFoundObjectResult(body),
            409 => new ConflictObjectResult(body),
            _ => new BadRequestObjectResult(body)
        };
    }
}
