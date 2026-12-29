using AutomationService.Models;
using Microsoft.EntityFrameworkCore;

namespace AutomationService.Data;

public class SessionRepository
{
    private readonly AutomationDbContext _db;

    public SessionRepository(AutomationDbContext db)
    {
        _db = db;
    }

    public string CreateSession(SessionRecord session)
    {
        _db.Sessions.Add(new SessionEntity
        {
            Id = session.Id,
            JobId = session.JobId,
            StartTime = session.StartTime,
            EndTime = session.EndTime,
            Result = session.Result,
            TriggerType = session.TriggerType,
            TriggerConfig = session.TriggerConfig
        });
        // Keep the job row's last run current; a session older than the stored last run leaves it unchanged.
        var job = _db.Jobs.Find(session.JobId);
        if (job != null && string.CompareOrdinal(session.StartTime, job.LastRunAt) >= 0)
        {
            job.LastRunAt = session.StartTime;
            job.LastRunStatus = null;
        }
        _db.SaveChanges();
        return session.Id;
    }

    public void UpdateSession(string sessionId, string result, string endTime, List<TaskLogRecord> taskLogs)
    {
        var session = _db.Sessions.Find(sessionId);
        if (session != null)
        {
            session.Result = result;
            session.EndTime = endTime;
            var job = _db.Jobs.Find(session.JobId);
            if (job != null && job.LastRunAt == session.StartTime)
                job.LastRunStatus = result;
        }
        // A run that reported each step as it finished already has these rows: the list written
        // here is the complete one, so it replaces them instead of duplicating them.
        _db.TaskLogs.Where(tl => tl.SessionId == sessionId).ExecuteDelete();
        foreach (var log in taskLogs)
        {
            _db.TaskLogs.Add(ToTaskLogEntity(sessionId, log));
        }
        _db.SaveChanges();
    }

    /// <summary>
    /// Writes one finished task while the session is still running, so progress can be followed
    /// during the run instead of only after it. UpdateSession replaces the whole list at the end.
    /// </summary>
    public void AddTaskLog(string sessionId, TaskLogRecord log)
    {
        _db.TaskLogs.Add(ToTaskLogEntity(sessionId, log));
        _db.SaveChanges();
    }

    private static TaskLogEntity ToTaskLogEntity(string sessionId, TaskLogRecord log) => new TaskLogEntity
    {
        SessionId = sessionId,
        TaskId = log.TaskId,
        TaskName = log.TaskName,
        StartTime = log.StartTime,
        EndTime = log.EndTime,
        Result = log.Result,
        ExitCode = log.ExitCode,
        StdOut = Truncate(log.StdOut),
        StdErr = Truncate(log.StdErr),
        OrderInSession = log.OrderInSession
    };

    public List<SessionSummary> GetSessions(string? jobId, DateTime? from, DateTime? to, string? result, string? q, int page, int pageSize, out int total)
    {
        IQueryable<SessionEntity> query = _db.Sessions;

        if (!string.IsNullOrEmpty(jobId))
            query = query.Where(s => s.JobId == jobId);
        if (from.HasValue)
        {
            var fromStr = from.Value.ToString("O");
            query = query.Where(s => s.StartTime.CompareTo(fromStr) >= 0);
        }
        if (to.HasValue)
        {
            var toStr = to.Value.ToString("O");
            query = query.Where(s => s.StartTime.CompareTo(toStr) <= 0);
        }
        if (!string.IsNullOrEmpty(result))
            query = query.Where(s => s.Result == result);

        IQueryable<SessionEntity> onPage;
        if (!string.IsNullOrEmpty(q))
        {
            // Matching reads the whole output of every task it looks at, so it runs once: the ids it finds are both the
            // count and what the page is cut from.
            var found = query
                .Where(s => _db.TaskLogs
                    .Any(tl => tl.SessionId == s.Id &&
                        (tl.StdOut != null && tl.StdOut.Contains(q) || tl.StdErr != null && tl.StdErr.Contains(q))))
                .OrderByDescending(s => s.StartTime)
                .Select(s => s.Id)
                .ToList();
            total = found.Count;
            var ids = found.Skip((page - 1) * pageSize).Take(pageSize).ToList();
            onPage = _db.Sessions.Where(s => ids.Contains(s.Id)).OrderByDescending(s => s.StartTime);
        }
        else
        {
            total = query.Count();
            onPage = query.OrderByDescending(s => s.StartTime).Skip((page - 1) * pageSize).Take(pageSize);
        }

        var sessions = onPage
            .Select(s => new SessionSummary
            {
                SessionId = s.Id,
                JobId = s.JobId,
                JobName = _db.Jobs.Where(j => j.Id == s.JobId).Select(j => j.Name).FirstOrDefault() ?? "",
                StartTime = s.StartTime,
                EndTime = s.EndTime,
                Result = s.Result,
                TriggerType = s.TriggerType
            })
            .ToList();

        return sessions;
    }

    public SessionDetail? GetSessionDetail(string sessionId)
    {
        var session = _db.Sessions.FirstOrDefault(s => s.Id == sessionId);
        if (session == null) return null;

        var jobName = _db.Jobs.Where(j => j.Id == session.JobId).Select(j => j.Name).FirstOrDefault() ?? "";

        var taskLogs = _db.TaskLogs
            .Where(tl => tl.SessionId == sessionId)
            .OrderBy(tl => tl.OrderInSession)
            .Select(tl => new TaskLogRecord
            {
                TaskId = tl.TaskId,
                TaskName = tl.TaskName,
                StartTime = tl.StartTime,
                EndTime = tl.EndTime,
                Result = tl.Result,
                ExitCode = tl.ExitCode,
                StdOut = tl.StdOut,
                StdErr = tl.StdErr,
                OrderInSession = tl.OrderInSession
            }).ToList();

        return new SessionDetail
        {
            SessionId = session.Id,
            JobId = session.JobId,
            JobName = jobName,
            StartTime = session.StartTime,
            EndTime = session.EndTime,
            Result = session.Result,
            TriggerType = session.TriggerType,
            Tasks = taskLogs
        };
    }

    /// <summary>
    /// Loads session details for the given ids in one batch per table. Ids with no session are left out. With
    /// <paramref name="maxOutputChars"/> the task output is cut in the database itself, which is what an export of many
    /// sessions needs - the whole text of thousands of tasks is not wanted in memory at once.
    /// </summary>
    public Dictionary<string, SessionDetail> GetSessionDetails(IReadOnlyCollection<string> sessionIds, int? maxOutputChars = null)
    {
        var sessions = _db.Sessions.Where(s => sessionIds.Contains(s.Id)).ToList();
        var jobIds = sessions.Select(s => s.JobId).Distinct().ToList();
        var jobNames = _db.Jobs.Where(j => jobIds.Contains(j.Id)).ToDictionary(j => j.Id, j => j.Name);

        var cap = maxOutputChars ?? 0;
        var taskLogs = _db.TaskLogs
            .Where(tl => sessionIds.Contains(tl.SessionId))
            .OrderBy(tl => tl.OrderInSession)
            .Select(tl => new { tl.SessionId, Task = new TaskLogRecord
            {
                TaskId = tl.TaskId,
                TaskName = tl.TaskName,
                StartTime = tl.StartTime,
                EndTime = tl.EndTime,
                Result = tl.Result,
                ExitCode = tl.ExitCode,
                StdOut = cap == 0 || tl.StdOut == null || tl.StdOut.Length <= cap ? tl.StdOut : tl.StdOut.Substring(0, cap),
                StdErr = cap == 0 || tl.StdErr == null || tl.StdErr.Length <= cap ? tl.StdErr : tl.StdErr.Substring(0, cap),
                OrderInSession = tl.OrderInSession
            } })
            .ToList()
            .GroupBy(x => x.SessionId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Task).ToList());

        return sessions.ToDictionary(session => session.Id, session => new SessionDetail
        {
            SessionId = session.Id,
            JobId = session.JobId,
            JobName = jobNames.TryGetValue(session.JobId, out var name) ? name : "",
            StartTime = session.StartTime,
            EndTime = session.EndTime,
            Result = session.Result,
            TriggerType = session.TriggerType,
            Tasks = taskLogs.TryGetValue(session.Id, out var tasks) ? tasks : new List<TaskLogRecord>()
        });
    }

    /// <summary>
    /// Number of tasks a job has, which is how many task logs a session of that job can produce.
    /// A running session only has logs for tasks that already finished, so this is the honest
    /// denominator for progress while a run is in flight. Zero once the job is gone.
    /// </summary>
    public int GetScheduledTaskCount(string jobId) => _db.Tasks.Count(t => t.JobId == jobId);

    public void DeleteSessionsOlderThan(DateTime date)
    {
        var dateStr = date.ToString("O");
        var expired = _db.Sessions.Where(s => s.StartTime.CompareTo(dateStr) < 0);
        var expiredIds = expired.Select(s => s.Id);

        // Set-based deletes; task logs go first while the sessions they reference still exist.
        using var tx = _db.Database.BeginTransaction();
        _db.TaskLogs.Where(tl => expiredIds.Contains(tl.SessionId)).ExecuteDelete();
        expired.ExecuteDelete();
        // A job whose newest session was just deleted falls back to its remaining newest session (or none).
        _db.Database.ExecuteSqlRaw("UPDATE \"Job\" " + AutomationDbContext.JobLastRunSet + " WHERE \"LastRunAt\" < {0}", dateStr);
        tx.Commit();
    }

    /// <summary>
    /// Keeps the recorded task output inside <paramref name="maxChars"/> characters over the whole table by dropping the
    /// text of the oldest tasks first. The session and its result stay; only the printout goes, and the row says where it
    /// went. Without this, one chatty task on a busy schedule could fill the database between two cleanups, and every
    /// nightly copy of the workspace would carry it.
    /// </summary>
    public void TrimTaskOutput(int maxChars)
    {
        const string Dropped = "[the task's output was dropped to keep the log within its size limit]";

        // The lengths are counted in the database; the text itself is not read.
        var rows = _db.TaskLogs
            .Where(t => t.StdOut != null || t.StdErr != null)
            .OrderBy(t => t.Id)
            .Select(t => new { t.Id, Chars = (t.StdOut == null ? 0 : t.StdOut.Length) + (t.StdErr == null ? 0 : t.StdErr.Length) })
            .ToList();

        var total = rows.Sum(r => (long)r.Chars);
        if (total <= maxChars) return;

        // Oldest first: the recent runs are the ones someone is looking at.
        var excess = total - maxChars;
        var ids = new List<int>();
        foreach (var row in rows)
        {
            ids.Add(row.Id);
            excess -= row.Chars;
            if (excess <= 0) break;
        }
        if (ids.Count == 0) return;

        _db.TaskLogs.Where(t => ids.Contains(t.Id))
            .ExecuteUpdate(u => u.SetProperty(t => t.StdOut, Dropped).SetProperty(t => t.StdErr, Dropped));
    }

    /// <summary>
    /// A task's output is kept in full up to <see cref="MaxOutputChars"/>: the Sessions page shows and searches this text,
    /// and the per-day log file that used to hold the whole printout was never read by anyone. A printout longer than the
    /// cap is cut and says so, because the database is copied every night and one chatty task must not fill it.
    /// </summary>
    private const int MaxOutputChars = 100_000;

    private static string? Truncate(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= MaxOutputChars) return value;
        // The cut is said out loud with the length it was cut from, so a reader can tell a long printout from a task that
        // stopped by itself; the point of the cut is not moved back to keep half a character pair.
        var cut = MaxOutputChars;
        if (char.IsHighSurrogate(value[cut - 1])) cut--;
        return value[..cut] + $"\n\n[output stopped after {cut} of {value.Length} characters]";
    }
}
