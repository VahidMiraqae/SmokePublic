using System;
using System.Threading.Tasks;
using AShort.Services;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public class StartupRequest
{
    public bool Enabled { get; set; }
}

/// <summary>
/// Read/control the AutomationService Windows service from the web UI.
/// Install/Update/Uninstall/Delete Data are privileged and stay in the WPF app;
/// these endpoints are unprivileged (status, start/stop/restart, startup toggle).
/// </summary>
[ApiController]
public class ServiceApiController : ControllerBase
{
    [HttpGet("/api/service/status")]
    public IActionResult GetStatus() => Ok(StatusPayload());

    [HttpPost("/api/service/start")]
    public Task<IActionResult> Start() => RunControlAsync(ServiceManager.Start);

    [HttpPost("/api/service/stop")]
    public Task<IActionResult> Stop() => RunControlAsync(ServiceManager.Stop);

    [HttpPost("/api/service/restart")]
    public Task<IActionResult> Restart() => RunControlAsync(ServiceManager.Restart);

    [HttpGet("/api/service/startup")]
    public IActionResult GetStartup() => Ok(new { enabled = StartupRegistration.IsEnabled() });

    [HttpPut("/api/service/startup")]
    public IActionResult SetStartup([FromBody] StartupRequest request)
    {
        try
        {
            StartupRegistration.SetEnabled(request.Enabled);
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ServiceCli.Flatten(ex) } });
        }

        return Ok(new { enabled = StartupRegistration.IsEnabled() });
    }

    private static async Task<IActionResult> RunControlAsync(Action action)
    {
        try
        {
            await Task.Run(action);
        }
        catch (Exception ex)
        {
            return new BadRequestObjectResult(new { error = new { message = ServiceCli.Flatten(ex) } });
        }

        return new OkObjectResult(StatusPayload());
    }

    private static object StatusPayload()
    {
        var info = ServiceManager.Query();
        return new
        {
            installed = info.Installed,
            status = info.Status?.ToString(),
            startType = info.StartType,
            account = info.Account,
            imagePath = info.ImagePath
        };
    }
}
