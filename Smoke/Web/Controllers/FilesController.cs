using Smoke.Files;

using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

/// <summary>
/// The file plans: named, ordered lists of copy and move steps that the Files page builds, saves and starts. One run
/// is active at a time, and the run is read by polling <c>/api/files/run</c> - the page asks again while it is open,
/// the way the Transfers page asks about BITS jobs. Nothing here is offered on the LAN (see
/// <see cref="Smoke.Web.LanAccess"/>): a plan carries this PC's paths, and starting one moves real files.
/// </summary>
[ApiController]
public class FilesController : ControllerBase
{
    private readonly FilePlanStore _store;
    private readonly FilePlanRunner _runner;

    public FilesController(FilePlanStore store, FilePlanRunner runner)
    {
        _store = store;
        _runner = runner;
    }

    [HttpGet("/api/files")]
    public IActionResult List() => Ok(new { plans = _store.GetAll() });

    [HttpPost("/api/files")]
    public IActionResult Add([FromBody] FilePlan input)
    {
        try
        {
            return Ok(new { plan = _store.Upsert(null, input) });
        }
        catch (ArgumentException ex) { return BadRequest(Error(ex.Message)); }
    }

    [HttpPut("/api/files/{id}")]
    public IActionResult Update(string id, [FromBody] FilePlan input)
    {
        try
        {
            var plan = _store.Upsert(id, input);
            if (plan == null) return NotFoundPlan();
            return Ok(new { plan });
        }
        catch (ArgumentException ex) { return BadRequest(Error(ex.Message)); }
    }

    [HttpDelete("/api/files/{id}")]
    public IActionResult Remove(string id) =>
        _store.Delete(id) ? Ok(new { id }) : NotFoundPlan();

    /// <summary>Starts a run of one plan. Refused while another run is going, so only one plan moves at a time.</summary>
    [HttpPost("/api/files/{id}/start")]
    public IActionResult Start(string id)
    {
        var plan = _store.Find(id);
        if (plan == null) return NotFoundPlan();
        try
        {
            return Ok(new { run = _runner.Start(plan) });
        }
        catch (ArgumentException ex) { return BadRequest(Error(ex.Message)); }
        catch (InvalidOperationException ex) { return Conflict(Error(ex.Message)); }
    }

    /// <summary>Where the run stands, whether one is going or not: the page reads this while it is open.</summary>
    [HttpGet("/api/files/run")]
    public IActionResult Run() => Ok(new { run = _runner.Status() });

    /// <summary>Stops after the file the run is working on.</summary>
    [HttpPost("/api/files/run/pause")]
    public IActionResult Pause() => ActOnRun(() => _runner.Pause());

    /// <summary>Carries on with a run that was paused.</summary>
    [HttpPost("/api/files/run/resume")]
    public IActionResult Resume() => ActOnRun(() => _runner.Resume());

    /// <summary>Stops the run where it stands. What has already been copied stays.</summary>
    [HttpPost("/api/files/run/cancel")]
    public IActionResult Cancel() => ActOnRun(() => _runner.Cancel());

    private IActionResult ActOnRun(Func<FileRunStatus> act)
    {
        try { return Ok(new { run = act() }); }
        catch (InvalidOperationException ex) { return Conflict(Error(ex.Message)); }
    }

    private IActionResult NotFoundPlan() =>
        NotFound(new { error = new { code = "ERR_NOT_FOUND", message = "That plan is not here any more." } });

    private static object Error(string message) => new { error = new { message } };
}
