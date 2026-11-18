using AShort.Machine;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

/// <summary>
/// Listening TCP ports with the process that owns each one, and the running processes. A process is stopped with
/// DELETE: a web page on another site cannot send DELETE without a preflight, which this API does not answer.
/// </summary>
[ApiController]
public class PortsController : ControllerBase
{
    [HttpGet("/api/ports")]
    public IActionResult Ports() => Guard(() => new { items = TcpListeners.Listening() });

    [HttpGet("/api/processes")]
    public IActionResult Processes() => Guard(() => new { items = ProcessControl.List() });

    [HttpDelete("/api/processes/{pid:int}")]
    public IActionResult Stop(int pid) => Guard(() => { ProcessControl.Stop(pid); return new { ok = true }; });

    private IActionResult Guard(Func<object> action)
    {
        try { return Ok(action()); }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }
}
