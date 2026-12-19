using System.Text.Json;
using AutomationService.Models;
using AutomationService.Data;
using AutomationService.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AutomationService.Controllers;

/// <summary>
/// CRUD operations for automation jobs. Jobs contain tasks, triggers, groups, and notification settings.
/// On create/update/enable/disable, the TriggerManager is notified to reschedule cron timers and file watchers.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
public class JobsController : ControllerBase
{
    private readonly JobRepository _jobRepo;
    private readonly SessionRepository _sessionRepo;
    private readonly JobRunner _jobRunner;
    private readonly TriggerManager? _triggerManager;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<JobsController> _logger;

    /// <summary>
    /// Initializes the jobs controller with required dependencies.
    /// </summary>
    public JobsController(
        JobRepository jobRepo,
        SessionRepository sessionRepo,
        JobRunner jobRunner,
        IServiceScopeFactory scopeFactory,
        ILogger<JobsController> logger,
        TriggerManager? triggerManager = null)
    {
        _jobRepo = jobRepo;
        _sessionRepo = sessionRepo;
        _jobRunner = jobRunner;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _triggerManager = triggerManager;
    }

    /// <summary>
    /// Returns all jobs with summary information including last run status and next scheduled run time.
    /// </summary>
    [HttpGet]
    public IActionResult GetAll()
    {
        var jobs = _jobRepo.GetAllJobs();
        return Ok(jobs);
    }

    /// <summary>
    /// Returns the full definition of a single job, including all tasks, groups, triggers, and notification settings.
    /// </summary>
    /// <param name="id">The job ID.</param>
    [HttpGet("{id}")]
    public IActionResult Get(string id)
    {
        var job = _jobRepo.GetJob(id);
        if (job == null)
            return NotFound(new { error = new { code = "ERR_JOB_NOT_FOUND", message = "Job not found." } });
        return Ok(job);
    }

    /// <summary>
    /// Creates a new job. The server generates all IDs. The job must have at least one task and a name.
    /// The newly created job's triggers are immediately scheduled.
    /// </summary>
    /// <param name="job">The job definition to create. Omit all ID fields — they are assigned by the server.</param>
    [HttpPost]
    public IActionResult Create([FromBody] JobDefinition job)
    {
        if (string.IsNullOrWhiteSpace(job.Name))
            return BadRequest(new { error = new { code = "ERR_VALIDATION", message = "Job name is required." } });
        if (job.Tasks == null || job.Tasks.Count == 0)
            return BadRequest(new { error = new { code = "ERR_VALIDATION", message = "Job must have at least one task." } });
        var id = _jobRepo.CreateJob(job);
        var created = _jobRepo.GetJob(id);
        _triggerManager?.OnJobUpdated(id);
        return Created($"/api/v1/jobs/{id}", created);
    }

    /// <summary>
    /// Replaces an existing job entirely. Include all tasks, triggers, and groups even if unchanged —
    /// any missing children will be deleted. Triggers are rescheduled after the update.
    /// </summary>
    /// <param name="id">The job ID to update.</param>
    /// <param name="job">The complete new job definition. Every child is recreated with a new ID: a
    /// group ID in the payload only labels that group for this request, so tasks that reference it
    /// stay together and the stored IDs are always server-generated.</param>
    [HttpPut("{id}")]
    public IActionResult Update(string id, [FromBody] JobDefinition job)
    {
        var existing = _jobRepo.GetJob(id);
        if (existing == null)
            return NotFound(new { error = new { code = "ERR_JOB_NOT_FOUND", message = "Job not found." } });
        _jobRepo.UpdateJob(id, job);
        var updated = _jobRepo.GetJob(id);
        _triggerManager?.OnJobUpdated(id);
        return Ok(updated);
    }

    /// <summary>Deletes a self-deleting job once its run has finished and been recorded.</summary>
    private void DeleteIfSelfDeleting(JobDefinition job) => DeleteIfSelfDeleting(job, _jobRepo);

    /// <summary>
    /// Same, for runs that outlive the request: they pass the repository from their own scope.
    /// </summary>
    private void DeleteIfSelfDeleting(JobDefinition job, JobRepository jobRepo)
    {
        if (!job.DeleteAfterRun) return;
        jobRepo.DeleteJob(job.Id);
        _triggerManager?.OnJobDeleted(job.Id);
    }

    /// <summary>
    /// Deletes a job and all its associated history, tasks, groups, and triggers.
    /// Running sessions are not interrupted — they will complete.
    /// </summary>
    /// <param name="id">The job ID to delete.</param>
    [HttpDelete("{id}")]
    public IActionResult Delete(string id)
    {
        var existing = _jobRepo.GetJob(id);
        if (existing == null)
            return NotFound(new { error = new { code = "ERR_JOB_NOT_FOUND", message = "Job not found." } });
        _jobRepo.DeleteJob(id);
        _triggerManager?.OnJobDeleted(id);
        return NoContent();
    }

    /// <summary>
    /// Enables a disabled job. Its triggers are scheduled immediately.
    /// </summary>
    /// <param name="id">The job ID to enable.</param>
    [HttpPost("{id}/enable")]
    public IActionResult Enable(string id)
    {
        var existing = _jobRepo.GetJob(id);
        if (existing == null)
            return NotFound(new { error = new { code = "ERR_JOB_NOT_FOUND", message = "Job not found." } });
        _jobRepo.SetEnabled(id, true);
        _triggerManager?.OnJobUpdated(id);
        return Ok(_jobRepo.GetJob(id));
    }

    /// <summary>
    /// Disables an enabled job. All triggers are unscheduled. The job definition is preserved.
    /// </summary>
    /// <param name="id">The job ID to disable.</param>
    [HttpPost("{id}/disable")]
    public IActionResult Disable(string id)
    {
        var existing = _jobRepo.GetJob(id);
        if (existing == null)
            return NotFound(new { error = new { code = "ERR_JOB_NOT_FOUND", message = "Job not found." } });
        _jobRepo.SetEnabled(id, false);
        _triggerManager?.OnJobDeleted(id);
        return Ok(_jobRepo.GetJob(id));
    }

    /// <summary>
    /// Starts a manual execution of the job and returns as soon as the session has been created.
    /// The run continues in the background: the session ID can be polled through
    /// GET /api/v1/sessions/{sessionId}/progress while the job is still executing, and the session
    /// row carries no result until the run finishes. A disabled job still runs - Enabled only
    /// gates triggers - so a manual run can test a job that is switched off.
    /// </summary>
    /// <param name="id">The job ID to run.</param>
    [HttpPost("{id}/run")]
    public IActionResult Run(string id)
    {
        var job = _jobRepo.GetJob(id);
        if (job == null)
            return NotFound(new { error = new { code = "ERR_JOB_NOT_FOUND", message = "Job not found." } });
        var sessionRecord = new SessionRecord
        {
            Id = Guid.NewGuid().ToString("N"),
            JobId = id,
            TriggerType = "Manual"
        };
        var context = CreateContext(sessionRecord.Id, job, "Manual");
        _sessionRepo.CreateSession(sessionRecord);
        RunInBackground(job, sessionRecord.Id, context);
        return Accepted(new { sessionId = sessionRecord.Id });
    }

    /// <summary>
    /// Executes a started session off the request thread. Repositories and JobRunner are scoped to
    /// the request, so the continuation builds its own scope: reusing the injected ones after the
    /// response would write to a database context that has already been disposed.
    /// </summary>
    private void RunInBackground(JobDefinition job, string sessionId, SessionContext context)
    {
        var scopeFactory = _scopeFactory;
        var logger = _logger;
        _ = Task.Run(async () =>
        {
            using var scope = scopeFactory.CreateScope();
            var jobRunner = scope.ServiceProvider.GetRequiredService<JobRunner>();
            var sessionRepo = scope.ServiceProvider.GetRequiredService<SessionRepository>();
            // The steps that finished are kept here as well as in the database, because UpdateSession
            // replaces the whole list: handing it an empty one for a run that threw would delete the
            // output of every step that had already run, which is what a failed run needs shown.
            var finished = new List<TaskLogRecord>();
            try
            {
                var trigger = new TriggerInfo { TriggerType = "Manual" };
                // Each finished task is stored as it finishes, so the progress endpoint has something
                // to show before the run ends; UpdateSession then writes the complete list.
                var sessionResult = await jobRunner.ExecuteAsync(job, trigger, context, log =>
                {
                    finished.Add(log);
                    sessionRepo.AddTaskLog(sessionId, log);
                });
                sessionRepo.UpdateSession(sessionId, sessionResult.Result, DateTime.UtcNow.ToString("O"), sessionResult.TaskLogs);
                DeleteIfSelfDeleting(job, scope.ServiceProvider.GetRequiredService<JobRepository>());
            }
            catch (Exception ex)
            {
                // The session already exists, so record a verdict: a row left without one reads as
                // a run that is still going. The steps that did run keep their output.
                logger.LogError(ex, "Manual run of job {JobId} failed", job.Id);
                try
                {
                    sessionRepo.UpdateSession(sessionId, "Failure", DateTime.UtcNow.ToString("O"), finished);
                }
                catch (Exception inner)
                {
                    logger.LogError(inner, "Could not record the failed manual run of job {JobId}", job.Id);
                }
            }
        });
    }

    /// <summary>
    /// Returns paginated session history for a specific job. Filter by date range and result.
    /// </summary>
    /// <param name="id">The job ID.</param>
    /// <param name="from">Optional ISO 8601 start date filter.</param>
    /// <param name="to">Optional ISO 8601 end date filter.</param>
    /// <param name="result">Optional result filter: Success, Failure, or Interrupted.</param>
    /// <param name="page">1-based page number (default 1).</param>
    /// <param name="pageSize">Items per page (default 20, max 100).</param>
    [HttpGet("{id}/sessions")]
    public IActionResult GetSessions(string id, [FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? result, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var fromDate = from != null ? DateTime.Parse(from) : (DateTime?)null;
        var toDate = to != null ? DateTime.Parse(to) : (DateTime?)null;
        var sessions = _sessionRepo.GetSessions(id, fromDate, toDate, result, null, page, pageSize, out var total);
        return Ok(new { items = sessions, totalCount = total });
    }

    /// <summary>
    /// Exports the full job definition as a downloadable JSON file. Use POST /jobs/import to re-import it.
    /// </summary>
    /// <param name="id">The job ID to export.</param>
    [HttpGet("{id}/export")]
    public IActionResult Export(string id)
    {
        var job = _jobRepo.GetJob(id);
        if (job == null)
            return NotFound(new { error = new { code = "ERR_JOB_NOT_FOUND", message = "Job not found." } });
        var json = JsonSerializer.Serialize(job);
        return File(System.Text.Encoding.UTF8.GetBytes(json), "application/json", $"{job.Name}.json");
    }

    /// <summary>
    /// Imports a job from a JSON body (same format as export). The server generates new IDs.
    /// </summary>
    /// <param name="job">The job definition to import.</param>
    [HttpPost("import")]
    public IActionResult Import([FromBody] JobDefinition job)
    {
        if (string.IsNullOrWhiteSpace(job.Name))
            return BadRequest(new { error = new { code = "ERR_VALIDATION", message = "Job name is required." } });
        var id = _jobRepo.CreateJob(job);
        var created = _jobRepo.GetJob(id);
        return Created($"/api/v1/jobs/{id}", created);
    }

    private static SessionContext CreateContext(string sessionId, JobDefinition job, string triggerType)
    {
        return new SessionContext
        {
            Session = new SessionMetadata
            {
                SessionId = sessionId,
                JobId = job.Id,
                JobName = job.Name,
                StartedAtUtc = DateTime.UtcNow.ToString("O"),
                TriggerType = triggerType
            },
            Trigger = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["type"] = triggerType,
                ["triggeredAtUtc"] = DateTime.UtcNow.ToString("O")
            }
        };
    }

    /// <summary>
    /// Triggers the job via the Custom Event endpoint. Used for external applications to fire a job via API.
    /// </summary>
    /// <param name="id">The job ID to trigger.</param>
    /// <param name="payload">Optional JSON payload to store in the session context as trigger.payload.</param>
    [HttpPost("{id}/trigger/custom")]
    public async Task<IActionResult> CustomTrigger(string id, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] JsonElement? payload = null)
    {
        var job = _jobRepo.GetJob(id);
        if (job == null)
            return NotFound(new { error = new { code = "ERR_JOB_NOT_FOUND", message = "Job not found." } });
        var trigger = new TriggerInfo { TriggerType = "CustomEvent" };
        var sessionRecord = new SessionRecord { Id = Guid.NewGuid().ToString("N"), JobId = id, TriggerType = "CustomEvent" };
        var context = CreateContext(sessionRecord.Id, job, "CustomEvent");
        if (payload.HasValue)
            context.Trigger["payload"] = payload.Value.Clone();
        _sessionRepo.CreateSession(sessionRecord);
        var sessionResult = await _jobRunner.ExecuteAsync(job, trigger, context);
        _sessionRepo.UpdateSession(sessionRecord.Id, sessionResult.Result, DateTime.UtcNow.ToString("O"), sessionResult.TaskLogs);
        DeleteIfSelfDeleting(job);
        return Accepted(new { sessionId = sessionRecord.Id });
    }
}
