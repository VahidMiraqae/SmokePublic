using AShort.Machine;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public sealed record EnvValueRequest(string? Value);

/// <summary>Environment variables. User variables can be set and deleted; system variables are only listed.</summary>
[ApiController]
public class EnvironmentController : ControllerBase
{
    [HttpGet("/api/env")]
    public IActionResult List() => Ok(Current());

    [HttpPut("/api/env/{name}")]
    public IActionResult Set(string name, [FromBody] EnvValueRequest? request) =>
        Guard(() => { UserEnvironment.Set(name, request?.Value ?? string.Empty); return Current(); });

    [HttpDelete("/api/env/{name}")]
    public IActionResult Remove(string name) =>
        Guard(() => { UserEnvironment.Remove(name); return Current(); });

    private static object Current() => new
    {
        user = UserEnvironment.Get(EnvironmentVariableTarget.User),
        system = UserEnvironment.Get(EnvironmentVariableTarget.Machine),
    };

    private IActionResult Guard(Func<object> action)
    {
        try { return Ok(action()); }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }
}
