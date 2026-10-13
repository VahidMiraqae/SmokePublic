using AutomationService.Data;
using Microsoft.AspNetCore.Mvc;

namespace AutomationService.Controllers;

/// <summary>
/// Query job execution history, view detailed per-task results, export sessions, and check running progress.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
public class SessionsController : ControllerBase
{
    private readonly SessionRepository _sessionRepo;

    /// <summary>
    /// Initializes the sessions controller.
    /// </summary>
    public SessionsController(SessionRepository sessionRepo)
    {
        _sessionRepo = sessionRepo;
    }

    /// <summary>
    /// Returns paginated session summaries across all jobs, with optional filters for jobId, date range, result, and full-text search.
    /// </summary>
    /// <param name="jobId">Optional: filter by job ID.</param>
    /// <param name="from">Optional: ISO 8601 start date-time filter.</param>
    /// <param name="to">Optional: ISO 8601 end date-time filter.</param>
    /// <param name="result">Optional: filter by result (Success, Failure, Interrupted).</param>
    /// <param name="q">Optional: full-text search in task stdout/stderr.</param>
    /// <param name="page">1-based page number (default 1).</param>
    /// <param name="pageSize">Items per page (default 20, max 100).</param>
    [HttpGet]
    public IActionResult GetAll([FromQuery] string? jobId, [FromQuery] string? from, [FromQuery] string? to,
        [FromQuery] string? result, [FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var fromDate = from != null ? DateTime.Parse(from) : (DateTime?)null;
        var toDate = to != null ? DateTime.Parse(to) : (DateTime?)null;
        var sessions = _sessionRepo.GetSessions(jobId, fromDate, toDate, result, q, page, pageSize);
        return Ok(new { items = sessions, totalCount = sessions.Count });
    }

    /// <summary>
    /// Returns the full detail of a single session, including per-task results with stdout, stderr, exit codes, and timing.
    /// </summary>
    /// <param name="sessionId">The session ID to inspect.</param>
    [HttpGet("{sessionId}")]
    public IActionResult GetDetail(string sessionId)
    {
        var detail = _sessionRepo.GetSessionDetail(sessionId);
        if (detail == null)
            return NotFound(new { error = new { code = "ERR_SESSION_NOT_FOUND", message = "Session not found." } });
        return Ok(detail);
    }

    /// <summary>
    /// Deletes all sessions and task logs older than the specified date.
    /// </summary>
    /// <param name="olderThan">ISO 8601 date-time. All sessions with startTime before this will be deleted.</param>
    [HttpDelete]
    public IActionResult DeleteOlderThan([FromQuery] string olderThan)
    {
        var date = DateTime.Parse(olderThan);
        _sessionRepo.DeleteSessionsOlderThan(date);
        return NoContent();
    }

    /// <summary>
    /// Exports session data as a downloadable CSV or plain text file. Supports the same filters as GET /sessions.
    /// </summary>
    /// <param name="jobId">Optional: filter by job ID.</param>
    /// <param name="from">Optional: ISO 8601 start date-time filter.</param>
    /// <param name="to">Optional: ISO 8601 end date-time filter.</param>
    /// <param name="result">Optional: filter by result.</param>
    /// <param name="format">Export format: "csv" or "txt" (default csv).</param>
    [HttpGet("export")]
    public IActionResult Export([FromQuery] string? jobId, [FromQuery] string? from, [FromQuery] string? to,
        [FromQuery] string? result, [FromQuery] string format = "csv")
    {
        var fromDate = from != null ? DateTime.Parse(from) : (DateTime?)null;
        var toDate = to != null ? DateTime.Parse(to) : (DateTime?)null;
        var sessions = _sessionRepo.GetSessions(jobId, fromDate, toDate, result, null, 1, 10000);

        if (format == "txt")
        {
            var lines = new List<string>();
            foreach (var s in sessions)
            {
                var detail = _sessionRepo.GetSessionDetail(s.SessionId);
                if (detail == null) continue;
                lines.Add($"Session: {detail.SessionId}");
                lines.Add($"Job: {detail.JobName} ({detail.JobId})");
                lines.Add($"Trigger: {detail.TriggerType}");
                lines.Add($"Result: {detail.Result ?? "Running"}");
                lines.Add($"Start: {detail.StartTime}  End: {detail.EndTime ?? "N/A"}");
                lines.Add("Tasks:");
                foreach (var t in detail.Tasks)
                {
                    lines.Add($"  [{t.Result}] {t.TaskName}  Exit: {t.ExitCode?.ToString() ?? "-"}");
                    if (!string.IsNullOrWhiteSpace(t.StdOut)) lines.Add($"    StdOut: {t.StdOut}");
                    if (!string.IsNullOrWhiteSpace(t.StdErr)) lines.Add($"    StdErr: {t.StdErr}");
                }
                lines.Add("");
            }
            var txt = string.Join(Environment.NewLine, lines);
            return File(System.Text.Encoding.UTF8.GetBytes(txt), "text/plain", "sessions.txt");
        }
        else
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("SessionId,JobId,JobName,TriggerType,Result,StartTime,EndTime,TaskName,TaskResult,TaskExitCode,TaskStdOut,TaskStdErr");
            foreach (var s in sessions)
            {
                var detail = _sessionRepo.GetSessionDetail(s.SessionId);
                if (detail == null) continue;
                foreach (var t in detail.Tasks)
                {
                    sb.AppendLine($"\"{detail.SessionId}\",\"{detail.JobId}\",\"{detail.JobName}\",\"{detail.TriggerType}\",\"{detail.Result}\",\"{detail.StartTime}\",\"{detail.EndTime}\",\"{t.TaskName}\",\"{t.Result}\",{t.ExitCode?.ToString() ?? ""},\"{t.StdOut?.Replace("\"", "\"\"")}\",\"{t.StdErr?.Replace("\"", "\"\"")}\"");
                }
            }
            return File(System.Text.Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "sessions.csv");
        }
    }

    /// <summary>
    /// Returns the live progress of a running session, including completion percentage and current task statuses.
    /// </summary>
    /// <param name="sessionId">The session ID to check.</param>
    [HttpGet("{sessionId}/progress")]
    public IActionResult GetProgress(string sessionId)
    {
        var detail = _sessionRepo.GetSessionDetail(sessionId);
        if (detail == null)
            return NotFound(new { error = new { code = "ERR_SESSION_NOT_FOUND", message = "Session not found." } });
        var completed = detail.Tasks.Count(t => t.Result == "Success" || t.Result == "Failed" || t.Result == "Skipped");
        var total = detail.Tasks.Count;
        var percentage = total > 0 ? (int)(completed * 100.0 / total) : 100;
        return Ok(new { sessionId, status = detail.Result ?? "Running", completionPercentage = percentage, tasks = detail.Tasks });
    }
}
