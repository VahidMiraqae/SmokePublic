using Smoke.AiGateway.Core;
using Smoke.AiGateway.OpenCode;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

/// <summary>
/// The OpenCode tab: everything happens on this PC, with no SSH. It reports what opencode's config
/// and tools look like, merges the local provider into the config (backup first), stores the key in
/// the user environment, installs or removes the two tool plugins, finds or installs ffmpeg, and
/// runs the setup's own tests against the gateway.
///
/// The manager is built per request from the gateway settings, so it always follows the host the
/// dashboard is watching; it holds no state of its own.
/// </summary>
[ApiController]
public class OpenCodeController : ControllerBase
{
    private readonly OpenCodeManager _manager;

    public OpenCodeController(GatewayManager gateway) => _manager = new OpenCodeManager(gateway);

    /// <summary>What the config file holds, where everything lives, and whether the key and ffmpeg are there.</summary>
    [HttpGet("/api/opencode")]
    public IActionResult Get()
    {
        return Ok(new
        {
            config = _manager.Status(),
            configPath = _manager.ConfigPath,
            toolDir = _manager.ToolDir,
            keySet = _manager.IsKeySet(),
            ffmpeg = _manager.FindFfmpeg(),
            tools = _manager.ToolStates(),
        });
    }

    /// <summary>
    /// Merges the provider into opencode's config file with the two switches the tab offers. The old
    /// file is kept as a timestamped backup; an unreadable existing config is refused before anything
    /// is written, and the backup path comes back so the page can name it.
    /// </summary>
    [HttpPost("/api/opencode/apply")]
    public IActionResult Apply([FromBody] OpenCodeApplyRequest request)
    {
        try
        {
            var (notes, backup) = _manager.Apply(request.ImageInput, request.SetAsDefault);
            return Ok(new { notes, backup });
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    /// <summary>
    /// Stores the key in the user environment variable and in this process, so a test right afterwards
    /// can use it. opencode itself picks the new value up when it is restarted.
    /// </summary>
    [HttpPost("/api/opencode/key")]
    public IActionResult SetKey([FromBody] OpenCodeKeyRequest request)
    {
        try
        {
            return Ok(new { ok = true, note = _manager.SetKey(request.Value ?? "") });
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    /// <summary>
    /// Installs or removes one tool plugin (video: describe_video.ts, image: generate_image.ts) from
    /// the copies embedded in this build. Installing over a different version keeps a backup; removing
    /// keeps one too, so nothing is lost by either press.
    /// </summary>
    [HttpPost("/api/opencode/tools")]
    public IActionResult Tools([FromBody] OpenCodeToolsRequest request)
    {
        try
        {
            return Ok(new { notes = _manager.Tools(request.Tool ?? "", request.Action ?? "") });
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    /// <summary>
    /// Installs ffmpeg through winget. Refuses when ffmpeg is already found - the button exists to
    /// fill a missing tool, not to reinstall one. The exit code comes back as winget gave it, and the
    /// path is looked up again afterwards.
    /// </summary>
    [HttpPost("/api/opencode/ffmpeg/install")]
    public async Task<IActionResult> InstallFfmpeg()
    {
        try
        {
            var (exitCode, path) = await _manager.InstallFfmpegAsync(HttpContext.RequestAborted);
            return Ok(new { exitCode, path });
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    /// <summary>
    /// Runs one test against the gateway: server (liveliness and key), completion, video or image.
    /// The answer is honest about what stopped it - a missing key, a missing ffmpeg, or what the
    /// server itself replied - so a failure names the cause instead of just failing.
    /// </summary>
    [HttpPost("/api/opencode/test")]
    public async Task<IActionResult> Test([FromBody] OpenCodeTestRequest request)
    {
        try
        {
            var (ok, message) = await _manager.TestAsync(request.Kind ?? "", HttpContext.RequestAborted);
            return Ok(new { ok, message });
        }
        catch (Exception ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }
}

/// <summary>One config write: whether the model may take images, and whether it becomes the default.</summary>
public sealed record OpenCodeApplyRequest(bool ImageInput, bool SetAsDefault);

/// <summary>The API key to store in the user environment.</summary>
public sealed record OpenCodeKeyRequest(string? Value);

/// <summary>One tool plugin change: video or image, install or remove.</summary>
public sealed record OpenCodeToolsRequest(string? Tool, string? Action);

/// <summary>One setup test: server, completion, video or image.</summary>
public sealed record OpenCodeTestRequest(string? Kind);
