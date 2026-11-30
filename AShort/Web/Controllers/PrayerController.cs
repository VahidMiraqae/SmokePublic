using AShort.Data;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

/// <summary>Prayer and sun times for the Prayer page. The calculation lives only in Data/PrayerTimes.cs.</summary>
[ApiController]
public class PrayerController : ControllerBase
{
    /// <summary>
    /// Instants (ms since epoch, UTC) for the calendar date y-m-d at the place, and for the day after it.
    /// Each map is keyed as <see cref="PrayerTimes.Day"/>; a null value means the event does not happen that day.
    /// </summary>
    [HttpGet("/api/prayer/day")]
    public IActionResult Day([FromQuery] double lat, [FromQuery] double lon, [FromQuery] int y, [FromQuery] int m, [FromQuery] int d)
    {
        try
        {
            var date = new DateTimeOffset(y, m, d, 0, 0, 0, TimeSpan.Zero);
            var tomorrow = date.AddDays(1);
            return Ok(new
            {
                today = PrayerTimes.InstantsFor(lat, lon, y, m, d),
                tomorrow = PrayerTimes.InstantsFor(lat, lon, tomorrow.Year, tomorrow.Month, tomorrow.Day),
            });
        }
        catch (ArgumentOutOfRangeException)
        {
            return BadRequest(new { error = new { message = "Invalid date." } });
        }
    }
}
