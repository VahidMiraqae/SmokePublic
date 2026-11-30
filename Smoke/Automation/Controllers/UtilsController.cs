using Cronos;
using Microsoft.AspNetCore.Mvc;

namespace AutomationService.Controllers;

/// <summary>
/// Utility endpoints for cron expression preview and other helper functions.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
public class UtilsController : ControllerBase
{
    /// <summary>
    /// Parses a cron expression and returns the next N upcoming run times.
    /// Useful for verifying that a cron expression will fire when expected.
    /// Supports 6-field Quartz-compatible expressions with seconds.
    /// Use "?" in the day-of-week field when day-of-month controls scheduling.
    /// </summary>
    /// <param name="expression">The 6-field cron expression (seconds minutes hours day month day-of-week). Example: "0 * * * * ?" for every minute.</param>
    /// <param name="count">Number of upcoming times to return (max 10, default 10).</param>
    [HttpGet("cron-preview")]
    public IActionResult CronPreview([FromQuery] string expression, [FromQuery] int count = 10)
    {
        if (string.IsNullOrWhiteSpace(expression))
            return BadRequest(new { error = new { code = "ERR_VALIDATION", message = "Cron expression is required." } });

        try
        {
            var cron = CronExpression.Parse(expression, CronFormat.IncludeSeconds);
            var times = new List<string>();
            var next = DateTime.UtcNow;
            for (int i = 0; i < Math.Min(count, 10); i++)
            {
                var occurrence = cron.GetNextOccurrence(next, TimeZoneInfo.Utc);
                if (occurrence == null) break;
                times.Add(occurrence.Value.ToString("O"));
                next = occurrence.Value.AddSeconds(1);
            }
            return Ok(new { nextTimes = times });
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { code = "ERR_VALIDATION", message = $"Invalid cron expression: {ex.Message}" } });
        }
    }
}
