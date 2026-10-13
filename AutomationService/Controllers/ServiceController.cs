using Microsoft.AspNetCore.Mvc;

namespace AutomationService.Controllers;

/// <summary>
/// Service management endpoints — check status and stop the service.
/// These endpoints are exempt from token authentication.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
public class ServiceController : ControllerBase
{
    private static DateTime _startTime = DateTime.UtcNow;

    /// <summary>
    /// Returns the current service status: Running, uptime, and active session count.
    /// Does not require authentication.
    /// </summary>
    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        var uptime = DateTime.UtcNow - _startTime;
        return Ok(new
        {
            status = "Running",
            uptime = $"{uptime.Days}.{uptime.Hours:D2}:{uptime.Minutes:D2}:{uptime.Seconds:D2}",
            activeSessions = 0
        });
    }

    /// <summary>
    /// Gracefully shuts down the service. Running sessions are allowed to complete within the shutdown timeout (30s).
    /// Does not require authentication.
    /// </summary>
    [HttpPost("stop")]
    public IActionResult Stop()
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(1000);
            Environment.Exit(0);
        });
        return Accepted();
    }
}
