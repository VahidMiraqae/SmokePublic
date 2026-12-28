using System.Globalization;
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
    private const int ExportBatchSize = 500;

    /// <summary>How far back a text search looks when the caller names no start: it reads the full output of every task in range.</summary>
    internal const int SearchDays = 7;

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
    /// <param name="q">Optional: text to find in task stdout/stderr. Without <paramref name="from"/> only the last <see cref="SearchDays"/> days are searched, and the answer says since when.</param>
    /// <param name="page">1-based page number (default 1).</param>
    /// <param name="pageSize">Items per page (default 20, max 100).</param>
    [HttpGet]
    public IActionResult GetAll([FromQuery] string? jobId, [FromQuery] string? from, [FromQuery] string? to,
        [FromQuery] string? result, [FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        if (!TryParseUtc(from, out var fromDate) || !TryParseUtc(to, out var toDate))
            return BadRequest(new { error = new { code = "ERR_INVALID_DATE", message = "from and to must be ISO 8601 date-times." } });
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        DateTime? searchedFrom = null;
        if (!string.IsNullOrEmpty(q) && fromDate is null)
            fromDate = searchedFrom = (toDate ?? DateTime.UtcNow).AddDays(-SearchDays);
        var sessions = _sessionRepo.GetSessions(jobId, fromDate, toDate, result, q, page, pageSize, out var total);
        return Ok(new { items = sessions, totalCount = total, page, pageSize, searchedFrom });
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
        if (!TryParseUtc(olderThan, out var date) || date == null)
            return BadRequest(new { error = new { code = "ERR_INVALID_DATE", message = "olderThan must be an ISO 8601 date-time." } });
        _sessionRepo.DeleteSessionsOlderThan(date.Value);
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
    public async Task<IActionResult> Export([FromQuery] string? jobId, [FromQuery] string? from, [FromQuery] string? to,
        [FromQuery] string? result, [FromQuery] string format = "csv")
    {
        if (!TryParseUtc(from, out var fromDate) || !TryParseUtc(to, out var toDate))
            return BadRequest(new { error = new { code = "ERR_INVALID_DATE", message = "from and to must be ISO 8601 date-times." } });
        var sessions = _sessionRepo.GetSessions(jobId, fromDate, toDate, result, null, 1, 10000, out _);

        // A task can now print far more than the export is worth: the file gets the first part of each stream, and the
        // sessions page is where the whole thing is read.
        const int exportOutputChars = 4000;

        if (format == "txt")
        {
            // Streamed like the CSV: ten thousand sessions of output must not be built up in memory first.
            Response.ContentType = "text/plain";
            Response.Headers["Content-Disposition"] = "attachment; filename=sessions.txt";
            await using var text = new System.IO.StreamWriter(Response.Body, new System.Text.UTF8Encoding(false), leaveOpen: true);
            for (var i = 0; i < sessions.Count; i += ExportBatchSize)
            {
                var batch = sessions.Skip(i).Take(ExportBatchSize).Select(s => s.SessionId).ToList();
                var details = _sessionRepo.GetSessionDetails(batch, exportOutputChars);
                foreach (var id in batch)
                {
                    if (!details.TryGetValue(id, out var detail)) continue;
                    await text.WriteLineAsync($"Session: {detail.SessionId}");
                    await text.WriteLineAsync($"Job: {detail.JobName} ({detail.JobId})");
                    await text.WriteLineAsync($"Trigger: {detail.TriggerType}");
                    await text.WriteLineAsync($"Result: {detail.Result ?? "Running"}");
                    await text.WriteLineAsync($"Start: {detail.StartTime}  End: {detail.EndTime ?? "N/A"}");
                    await text.WriteLineAsync("Tasks:");
                    foreach (var t in detail.Tasks)
                    {
                        await text.WriteLineAsync($"  [{t.Result}] {t.TaskName}  Exit: {t.ExitCode?.ToString() ?? "-"}");
                        if (!string.IsNullOrWhiteSpace(t.StdOut)) await text.WriteLineAsync($"    StdOut: {t.StdOut}");
                        if (!string.IsNullOrWhiteSpace(t.StdErr)) await text.WriteLineAsync($"    StdErr: {t.StdErr}");
                    }
                    await text.WriteLineAsync();
                }
            }
            await text.FlushAsync();
            return new EmptyResult();
        }
        else
        {
            // Rows are streamed in batches of sessions so the whole export is never held in memory.
            Response.ContentType = "text/csv";
            Response.Headers["Content-Disposition"] = "attachment; filename=sessions.csv";
            await using var writer = new System.IO.StreamWriter(Response.Body, new System.Text.UTF8Encoding(false), leaveOpen: true);
            await writer.WriteLineAsync("SessionId,JobId,JobName,TriggerType,Result,StartTime,EndTime,TaskName,TaskResult,TaskExitCode,TaskStdOut,TaskStdErr");
            for (var i = 0; i < sessions.Count; i += ExportBatchSize)
            {
                var batch = sessions.Skip(i).Take(ExportBatchSize).Select(s => s.SessionId).ToList();
                var details = _sessionRepo.GetSessionDetails(batch, exportOutputChars);
                foreach (var id in batch)
                {
                    if (!details.TryGetValue(id, out var detail)) continue;
                    foreach (var t in detail.Tasks)
                    {
                        await writer.WriteLineAsync($"\"{detail.SessionId}\",\"{detail.JobId}\",\"{detail.JobName}\",\"{detail.TriggerType}\",\"{detail.Result}\",\"{detail.StartTime}\",\"{detail.EndTime}\",\"{t.TaskName}\",\"{t.Result}\",{t.ExitCode?.ToString() ?? ""},\"{t.StdOut?.Replace("\"", "\"\"")}\",\"{t.StdErr?.Replace("\"", "\"\"")}\"");
                    }
                }
            }
            await writer.FlushAsync();
            return new EmptyResult();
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
        // A live session has no logs yet, or only for the tasks that already finished, so falling back
        // to the job's task count keeps the percentage real instead of reporting 100% before anything ran.
        var total = Math.Max(detail.Tasks.Count, _sessionRepo.GetScheduledTaskCount(detail.JobId));
        var percentage = total > 0 ? (int)(completed * 100.0 / total) : 100;
        return Ok(new { sessionId, status = detail.Result ?? "Running", completionPercentage = percentage, tasks = detail.Tasks });
    }

    /// <summary>
    /// Parses an optional ISO 8601 date-time and normalises it to UTC, matching the UTC times stored for sessions.
    /// </summary>
    private static bool TryParseUtc(string? value, out DateTime? utc)
    {
        utc = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;
        utc = parsed.UtcDateTime;
        return true;
    }
}
