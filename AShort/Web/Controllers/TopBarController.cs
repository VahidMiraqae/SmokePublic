using AShort.Services;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public class TopBarRequest
{
    public string Text { get; set; } = string.Empty;
    public string? Level { get; set; }
}

[ApiController]
public class TopBarController : ControllerBase
{
    // Posts a message to the always-on-top top bar. Level: info, success, warning or alert.
    [HttpPost("/api/topbar")]
    public IActionResult Post([FromBody] TopBarRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            return BadRequest(new { ok = false, error = "Text is required." });
        }

        var level = Enum.TryParse<TopBarLevel>(request.Level, ignoreCase: true, out var parsed)
            ? parsed
            : TopBarLevel.Info;
        var item = TopBarStore.Add(request.Text, level);
        return Ok(new { ok = true, id = item.Id });
    }

    [HttpGet("/api/topbar")]
    public IActionResult Get() => Ok(TopBarStore.Snapshot());

    [HttpDelete("/api/topbar")]
    public IActionResult Clear()
    {
        TopBarStore.Clear();
        return Ok(new { ok = true });
    }
}
