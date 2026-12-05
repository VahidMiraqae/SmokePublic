using System.Net.Http;
using Microsoft.AspNetCore.Mvc;
using Smoke.Sync;

namespace Smoke.Web.Controllers;

public sealed record SyncSectionsRequest(List<string>? Sections);

/// <summary>Syncs chosen data sections to a private GitHub repository. The token is the Vault entry named 'GitHub'.</summary>
[ApiController]
public class SyncController : ControllerBase
{
    private readonly DataSync _sync;

    public SyncController(DataSync sync) => _sync = sync;

    [HttpGet("/api/sync")]
    public IActionResult Status() => Ok(State());

    [HttpPut("/api/sync/sections")]
    public IActionResult SaveSections([FromBody] SyncSectionsRequest r)
    {
        var available = DataSync.AvailableSections();
        var config = DataSync.LoadConfig();
        config.Sections = (r.Sections ?? new List<string>()).Where(available.Contains).Distinct().ToList();
        DataSync.SaveConfig(config);
        return Ok(State());
    }

    [HttpPost("/api/sync/connect")]
    public Task<IActionResult> Connect() => Run(() => _sync.ConnectAsync());

    [HttpPost("/api/sync/push")]
    public Task<IActionResult> Push() => Run(() => _sync.PushAsync());

    [HttpPost("/api/sync/pull")]
    public Task<IActionResult> Pull() => Run(() => _sync.PullAsync());

    private async Task<IActionResult> Run(Func<Task> action)
    {
        try
        {
            await action();
            return Ok(State());
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = new { message = ex.Message } }); }
        catch (HttpRequestException ex) { return StatusCode(502, new { error = new { message = ex.Message } }); }
    }

    private object State()
    {
        var config = DataSync.LoadConfig();
        return new
        {
            gitInstalled = DataSync.GitInstalled(),
            connected = !string.IsNullOrEmpty(config.Owner),
            config.Owner,
            config.Repo,
            config.Sections,
            config.LastPush,
            config.LastPull,
            available = DataSync.AvailableSections(),
        };
    }
}
