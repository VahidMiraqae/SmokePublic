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
        }
        foreach (var log in taskLogs)
        {
            _db.TaskLogs.Add(new TaskLogEntity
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
            });
        }
        _db.SaveChanges();
    }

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

        if (!string.IsNullOrEmpty(q))
        {
            query = query.Where(s => _db.TaskLogs
                .Any(tl => tl.SessionId == s.Id &&
                    (tl.StdOut != null && tl.StdOut.Contains(q) || tl.StdErr != null && tl.StdErr.Contains(q))));
        }

        total = query.Count();
        var sessions = query
            .OrderByDescending(s => s.StartTime)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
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

    public void DeleteSessionsOlderThan(DateTime date)
    {
        var dateStr = date.ToString("O");
        var sessionIds = _db.Sessions
            .Where(s => s.StartTime.CompareTo(dateStr) < 0)
            .Select(s => s.Id)
            .ToList();

        var logs = _db.TaskLogs.Where(tl => sessionIds.Contains(tl.SessionId));
        _db.TaskLogs.RemoveRange(logs);

        var sessions = _db.Sessions.Where(s => sessionIds.Contains(s.Id));
        _db.Sessions.RemoveRange(sessions);

        _db.SaveChanges();
    }

    private static string? Truncate(string? value, int max = 1024)
    {
        if (string.IsNullOrEmpty(value)) return value;
        return value.Length <= max ? value : value[..max];
    }
}
