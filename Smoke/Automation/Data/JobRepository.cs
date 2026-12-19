using AutomationService.Models;
using Microsoft.EntityFrameworkCore;

namespace AutomationService.Data;

public class JobRepository
{
    private readonly AutomationDbContext _db;

    public JobRepository(AutomationDbContext db)
    {
        _db = db;
    }

    public List<JobSummary> GetAllJobs()
    {
        var jobs = _db.Jobs.OrderBy(j => j.Name).ToList();
        var now = DateTime.UtcNow;

        // Load all periodic triggers with cron expressions in one query
        var jobIds = jobs.Select(j => j.Id).ToList();
        var allTriggers = _db.Triggers
            .Where(t => jobIds.Contains(t.JobId) && t.Type == "Periodic")
            .ToList()
            .Where(t => !string.IsNullOrWhiteSpace(t.ConfigJson?.CronExpression))
            .ToDictionary(t => t.JobId, t => t.ConfigJson!.CronExpression!);

        var triggerCounts = _db.Triggers
            .Where(t => jobIds.Contains(t.JobId))
            .GroupBy(t => t.JobId)
            .Select(g => new { JobId = g.Key, Count = g.Count() })
            .ToDictionary(x => x.JobId, x => x.Count);
        var taskCounts = _db.Tasks
            .Where(t => jobIds.Contains(t.JobId))
            .GroupBy(t => t.JobId)
            .Select(g => new { JobId = g.Key, Count = g.Count() })
            .ToDictionary(x => x.JobId, x => x.Count);
        var groupCounts = _db.Groups
            .Where(g => jobIds.Contains(g.JobId) && g.ExecutionMode != "Sequential")
            .GroupBy(g => g.JobId)
            .Select(g => new { JobId = g.Key, Count = g.Count() })
            .ToDictionary(x => x.JobId, x => x.Count);

        return jobs.Select(j =>
        {
            string? nextRun = null;
            if (allTriggers.TryGetValue(j.Id, out var cronExpr))
            {
                try
                {
                    var expression = Cronos.CronExpression.Parse(cronExpr, Cronos.CronFormat.IncludeSeconds);
                    var next = expression.GetNextOccurrence(now, TimeZoneInfo.Utc);
                    if (next.HasValue)
                        nextRun = next.Value.ToString("O");
                }
                catch { }
            }

            return new JobSummary
            {
                Id = j.Id,
                Name = j.Name,
                Enabled = j.Enabled,
                LastRunStatus = j.LastRunStatus,
                LastRunTime = j.LastRunAt,
                NextRunTime = nextRun,
                TaskCount = taskCounts.TryGetValue(j.Id, out var tc) ? tc : 0,
                GroupCount = groupCounts.TryGetValue(j.Id, out var gc) ? gc : 0,
                TriggerCount = triggerCounts.TryGetValue(j.Id, out var trc) ? trc : 0
            };
        }).ToList();
    }

    public JobDefinition? GetJob(string jobId)
    {
        var jobEntity = _db.Jobs.Find(jobId);
        if (jobEntity == null) return null;

        return new JobDefinition
        {
            Id = jobEntity.Id,
            Name = jobEntity.Name,
            Enabled = jobEntity.Enabled,
            DeleteAfterRun = jobEntity.DeleteAfterRun,
            Notifications = new NotificationSettings
            {
                OnSuccess = jobEntity.NotificationOnSuccess,
                OnFailure = jobEntity.NotificationOnFailure,
                ThrottleSeconds = jobEntity.NotificationThrottleSeconds,
                SuccessText = jobEntity.NotificationSuccessText,
                FailureText = jobEntity.NotificationFailureText,
                EventLog = jobEntity.NotificationWriteToEventLog
            },
            Tasks = _db.Tasks
                .Where(t => t.JobId == jobId)
                .OrderBy(t => t.OrderIndex)
                .Select(t => new TaskDefinition
                {
                    Id = t.Id,
                    Order = t.OrderIndex,
                    Name = t.Name,
                    Type = t.Type,
                    Config = t.ConfigJson,
                    Critical = t.IsCritical,
                    TimeoutSeconds = t.TimeoutSeconds,
                    Retry = t.RetryMaxAttempts > 0
                        ? new RetryPolicy { MaxAttempts = t.RetryMaxAttempts, DelaySeconds = t.RetryDelaySeconds }
                        : null,
                    GroupId = t.GroupId
                }).ToList(),
            Groups = _db.Groups
                .Where(g => g.JobId == jobId)
                .Select(g => new GroupDefinition
                {
                    Id = g.Id,
                    ExecutionMode = g.ExecutionMode,
                    FailureBehavior = g.FailureBehavior
                }).ToList(),
            Triggers = _db.Triggers
                .Where(t => t.JobId == jobId)
                .Select(t => new TriggerDefinition
                {
                    Id = t.Id,
                    Type = t.Type,
                    Config = t.ConfigJson
                }).ToList()
        };
    }

    public string CreateJob(JobDefinition job)
    {
        job.Id = Guid.NewGuid().ToString("N");

        var jobEntity = new JobEntity
        {
            Id = job.Id,
            Name = job.Name,
            Enabled = job.Enabled,
            NotificationOnSuccess = job.Notifications.OnSuccess,
            NotificationOnFailure = job.Notifications.OnFailure,
            NotificationThrottleSeconds = job.Notifications.ThrottleSeconds,
            NotificationSuccessText = job.Notifications.SuccessText,
            NotificationFailureText = job.Notifications.FailureText,
            NotificationWriteToEventLog = job.Notifications.EventLog,
            DeleteAfterRun = job.DeleteAfterRun
        };
        _db.Jobs.Add(jobEntity);

        var groupIdMap = new Dictionary<string, string>();
        foreach (var group in job.Groups)
        {
            var newId = Guid.NewGuid().ToString("N");
            groupIdMap[group.Id] = newId;
            _db.Groups.Add(new TaskGroupEntity
            {
                Id = newId,
                JobId = job.Id,
                ExecutionMode = group.ExecutionMode,
                FailureBehavior = group.FailureBehavior
            });
        }

        foreach (var task in job.Tasks)
        {
            task.Id = Guid.NewGuid().ToString("N");
            // Same rule as UpdateJob: only a label declared by this request's groups becomes a
            // real group id, anything else leaves the task ungrouped.
            var mappedGroupId = task.GroupId != null && groupIdMap.TryGetValue(task.GroupId, out var newGid)
                ? newGid : null;
            task.GroupId = mappedGroupId;
            _db.Tasks.Add(new TaskEntity
            {
                Id = task.Id,
                JobId = job.Id,
                OrderIndex = task.Order,
                Name = task.Name,
                Type = task.Type,
                ConfigJson = task.Config,
                IsCritical = task.Critical,
                TimeoutSeconds = task.TimeoutSeconds,
                RetryMaxAttempts = task.Retry?.MaxAttempts ?? 0,
                RetryDelaySeconds = task.Retry?.DelaySeconds ?? 0,
                GroupId = mappedGroupId
            });
        }

        foreach (var trigger in job.Triggers)
        {
            trigger.Id = Guid.NewGuid().ToString("N");
            _db.Triggers.Add(new TriggerEntity
            {
                Id = trigger.Id,
                JobId = job.Id,
                Type = trigger.Type,
                ConfigJson = trigger.Config,
                ChainedJobId = trigger.Type == "Chained" ? trigger.Config.ChainedJobId : null,
                ChainedResult = trigger.Type == "Chained" ? trigger.Config.ChainedOnResult : null
            });
        }

        _db.SaveChanges();
        return job.Id;
    }

    public void UpdateJob(string jobId, JobDefinition job)
    {
        var existingJob = _db.Jobs.Find(jobId);
        if (existingJob == null) return;

        existingJob.Name = job.Name;
        existingJob.Enabled = job.Enabled;
        existingJob.DeleteAfterRun = job.DeleteAfterRun;
        existingJob.NotificationOnSuccess = job.Notifications.OnSuccess;
        existingJob.NotificationOnFailure = job.Notifications.OnFailure;
        existingJob.NotificationThrottleSeconds = job.Notifications.ThrottleSeconds;
        existingJob.NotificationSuccessText = job.Notifications.SuccessText;
        existingJob.NotificationFailureText = job.Notifications.FailureText;
        existingJob.NotificationWriteToEventLog = job.Notifications.EventLog;

        var existingTasks = _db.Tasks.Where(t => t.JobId == jobId).ToList();
        var existingGroups = _db.Groups.Where(g => g.JobId == jobId).ToList();
        var existingTriggers = _db.Triggers.Where(t => t.JobId == jobId).ToList();

        _db.Tasks.RemoveRange(existingTasks);
        _db.Groups.RemoveRange(existingGroups);
        _db.Triggers.RemoveRange(existingTriggers);

        // Group ids in the payload are labels for this request only: they tie a task to its
        // group, but their value is never stored. TaskGroupEntity.Id is a primary key shared by
        // every job, so keeping a caller's id (the flow designer names its groups flow-group-1,
        // flow-group-2, ...) makes the second branched workflow collide on insert. Mint a Guid
        // per group and rewrite each task to match, exactly like CreateJob does.
        var groupIdMap = new Dictionary<string, string>();
        foreach (var group in job.Groups)
        {
            var newId = Guid.NewGuid().ToString("N");
            if (!string.IsNullOrEmpty(group.Id)) groupIdMap[group.Id] = newId;
            group.Id = newId;
            _db.Groups.Add(new TaskGroupEntity
            {
                Id = newId,
                JobId = jobId,
                ExecutionMode = group.ExecutionMode,
                FailureBehavior = group.FailureBehavior
            });
        }

        foreach (var task in job.Tasks)
        {
            if (string.IsNullOrEmpty(task.Id)) task.Id = Guid.NewGuid().ToString("N");
            // A task whose group label is missing from the payload has nothing to join, so it
            // stays ungrouped rather than keeping a reference no job row can resolve.
            var mappedGroupId = task.GroupId != null && groupIdMap.TryGetValue(task.GroupId, out var newGid)
                ? newGid : null;
            task.GroupId = mappedGroupId;
            _db.Tasks.Add(new TaskEntity
            {
                Id = task.Id,
                JobId = jobId,
                OrderIndex = task.Order,
                Name = task.Name,
                Type = task.Type,
                ConfigJson = task.Config,
                IsCritical = task.Critical,
                TimeoutSeconds = task.TimeoutSeconds,
                RetryMaxAttempts = task.Retry?.MaxAttempts ?? 0,
                RetryDelaySeconds = task.Retry?.DelaySeconds ?? 0,
                GroupId = task.GroupId
            });
        }

        foreach (var trigger in job.Triggers)
        {
            if (string.IsNullOrEmpty(trigger.Id)) trigger.Id = Guid.NewGuid().ToString("N");
            _db.Triggers.Add(new TriggerEntity
            {
                Id = trigger.Id,
                JobId = jobId,
                Type = trigger.Type,
                ConfigJson = trigger.Config,
                ChainedJobId = trigger.Type == "Chained" ? trigger.Config.ChainedJobId : null,
                ChainedResult = trigger.Type == "Chained" ? trigger.Config.ChainedOnResult : null
            });
        }

        _db.SaveChanges();
    }

    public void DeleteJob(string jobId)
    {
        var sessions = _db.Sessions.Where(s => s.JobId == jobId).ToList();
        foreach (var s in sessions)
        {
            var logs = _db.TaskLogs.Where(l => l.SessionId == s.Id);
            _db.TaskLogs.RemoveRange(logs);
        }
        _db.Sessions.RemoveRange(sessions);
        DeleteJobData(jobId);
        _db.SaveChanges();
    }

    public void SetEnabled(string jobId, bool enabled)
    {
        var job = _db.Jobs.Find(jobId);
        if (job != null)
        {
            job.Enabled = enabled;
            _db.SaveChanges();
        }
    }

    private void DeleteJobData(string jobId)
    {
        var tasks = _db.Tasks.Where(t => t.JobId == jobId);
        _db.Tasks.RemoveRange(tasks);
        var groups = _db.Groups.Where(g => g.JobId == jobId);
        _db.Groups.RemoveRange(groups);
        var triggers = _db.Triggers.Where(t => t.JobId == jobId);
        _db.Triggers.RemoveRange(triggers);
        var job = _db.Jobs.Find(jobId);
        if (job != null) _db.Jobs.Remove(job);
    }
}
