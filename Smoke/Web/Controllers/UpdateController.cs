using Smoke.Services;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

/// <summary>Checks the public release repo for a newer Smoke and installs it (see AppUpdater).</summary>
[ApiController]
public class UpdateController : ControllerBase
{
    [HttpGet("/api/update")]
    public async Task<IActionResult> Check([FromQuery] bool force = false, CancellationToken ct = default)
    {
        try
        {
            return Ok(await AppUpdater.CheckAsync(force, ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ExceptionFormat.Flatten(ex) } });
        }
    }

    [HttpGet("/api/update/notes")]
    public async Task<IActionResult> Notes([FromQuery] int take = 10, CancellationToken ct = default)
    {
        try
        {
            return Ok(new { notes = await AppUpdater.NotesAsync(take, ct) });
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ExceptionFormat.Flatten(ex) } });
        }
    }

    [HttpPost("/api/update/install")]
    public async Task<IActionResult> Install(CancellationToken ct = default)
    {
        string version;
        try
        {
            version = await AppUpdater.InstallAsync(ct);
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ExceptionFormat.Flatten(ex) } });
        }

        // Close Smoke after the response has been sent. The helper script started by AppUpdater relaunches it.
        _ = Task.Run(async () =>
        {
            await Task.Delay(1500);
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                new Action(() => System.Windows.Application.Current.Shutdown()));
        });

        return Ok(new { installed = true, version, restarting = true });
    }
}
