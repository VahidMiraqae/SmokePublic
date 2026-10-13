using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

[ApiController]
public class InfoController : ControllerBase
{
    [HttpGet("/api/info")]
    public IActionResult Get()
    {
        return Ok(new
        {
            name = "AShort",
            version = typeof(InfoController).Assembly.GetName().Version?.ToString() ?? "1.0.0"
        });
    }

    [HttpGet("/api/ping")]
    public IActionResult Ping() => Ok(new { ok = true });
}
