using AShort.Services;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public class StartupRequest
{
    public bool Enabled { get; set; }
}

/// <summary>Per-user "start AShort when I sign in" toggle (Run registry key, no admin needed).</summary>
[ApiController]
[Route("api/startup")]
public class StartupController : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new { enabled = StartupRegistration.IsEnabled() });

    [HttpPut]
    public IActionResult Set([FromBody] StartupRequest request)
    {
        try
        {
            StartupRegistration.SetEnabled(request.Enabled);
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ExceptionFormat.Flatten(ex) } });
        }

        return Ok(new { enabled = StartupRegistration.IsEnabled() });
    }
}
