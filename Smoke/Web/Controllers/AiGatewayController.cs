using Smoke.AiGateway.Core;
using Smoke.AiGateway.Models;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

/// <summary>
/// The AI gateway section: a read-only dashboard of the model gateway on the AI server
/// (which slot is decoding, for whom, what waits in front of it, and who is sending traffic).
///
/// The gateway port is bound to the server's localhost, so every number here comes from one
/// snapshot script run over SSH. Nothing in this section sends a model request, so opening the
/// page never takes a slot. A failed read keeps the last view and reports the error.
/// </summary>
[ApiController]
public class AiGatewayController : ControllerBase
{
    private readonly GatewayManager _gateway;

    public AiGatewayController(GatewayManager gateway) => _gateway = gateway;

    /// <summary>Reads the gateway now and returns the whole dashboard. A read already running returns the last one.</summary>
    [HttpGet("/api/ai-gateway")]
    public async Task<IActionResult> Get()
    {
        var (view, error) = await _gateway.RefreshAsync();
        return Ok(new { view, error, settings = _gateway.Settings });
    }

    /// <summary>What the page already has, without touching the server.</summary>
    [HttpGet("/api/ai-gateway/state")]
    public IActionResult State()
    {
        var (view, error) = _gateway.Current;
        return Ok(new { view, error, settings = _gateway.Settings });
    }

    [HttpGet("/api/ai-gateway/settings")]
    public IActionResult Settings() => Ok(new { settings = _gateway.Settings });

    [HttpPut("/api/ai-gateway/settings")]
    public IActionResult SaveSettings([FromBody] GatewaySettings input)
    {
        try
        {
            _gateway.SaveSettings(input);
            return Ok(new { settings = _gateway.Settings });
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }
}
