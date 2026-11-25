using System.Text.Json;
using AShort.Data;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public sealed record LanSaveRequest(string[]? Allowed);

/// <summary>LAN access settings. The Settings-side routes are loopback-only; the allowed list is readable by any visitor so the LAN UI can hide what is not shared.</summary>
[ApiController]
public class LanController : ControllerBase
{
    [HttpGet("/api/lan")]
    public IActionResult Get()
    {
        if (!IsLocal()) return StatusCode(403);
        return Ok(State());
    }

    [HttpPut("/api/lan")]
    public IActionResult Save([FromBody] LanSaveRequest request)
    {
        if (!IsLocal()) return StatusCode(403);
        if (request.Allowed is null) return BadRequest(new { error = new { message = "allowed must be a list of section keys." } });

        var unknown = request.Allowed.FirstOrDefault(s => !LanAccess.Sections.Contains(s));
        if (unknown is not null) return BadRequest(new { error = new { message = $"Unknown section: {unknown}." } });

        var sections = request.Allowed.Distinct().ToList();
        KvStore.Update(LanAccess.StoreKey, _ => JsonSerializer.Serialize(new { sections }));
        return Ok(State());
    }

    [HttpGet("/api/lan/allowed")]
    public IActionResult Allowed() => Ok(new { allowed = LanAccess.Allowed() });

    private object State() => new { sections = LanAccess.Sections, allowed = LanAccess.Allowed() };

    private bool IsLocal() => LanAccess.IsLoopback(HttpContext.Connection.RemoteIpAddress);
}
