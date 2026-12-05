using AutomationService.Data;
using AutomationService.Models;
using System.IO;
using Cronos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Timer = System.Threading.Timer;

namespace AutomationService.Services;

public class TriggerManager : IHostedService, IDisposable
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TriggerManager> _logger;
    // Keyed by trigger id. The job id is kept so UnscheduleJob can dispose all timers of a job.
    private readonly Dictionary<string, (string JobId, Timer Timer)> _cronTimers = new();
    private readonly Dictionary<string, FileSystemWatcher> _fsWatchers = new();
    private readonly Dictionary<string, Timer> _fsDebounceTimers = new();
    private readonly Dictionary<string, List<FileSystemChange>> _fsChanges = new();
    private readonly Dictionary<string, DateTime> _fsWindowStartUtc = new();
    private readonly object _lock = new();

    private const int MaxTimerDelayMs = int.MaxValue;
    private static readonly TimeSpan MaxFileSystemDebounceWait = TimeSpan.FromSeconds(30);
    private const int MaxPendingFileSystemChanges = 1000;

    public TriggerManager(IServiceScopeFactory scopeFactory, ILogger<TriggerManager> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public event Action<string, SessionResult>? ChainedJobCompleted;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("TriggerManager starting");
        ReloadAllJobs();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("TriggerManager stopping");
        lock (_lock)
        {
            foreach (var entry in _cronTimers.Values)
                entry.Timer.Dispose();
            _cronTimers.Clear();

            foreach (var fsw in _fsWatchers.Values)
                fsw.Dispose();
            _fsWatchers.Clear();

            foreach (var timer in _fsDebounceTimers.Values)
                timer.Dispose();
            _fsDebounceTimers.Clear();
        }
        return Task.CompletedTask;
    }

    public void ReloadAllJobs()
    {
        lock (_lock)
        {
            foreach (var entry in _cronTimers.Values)
                entry.Timer.Dispose();
            _cronTimers.Clear();

            foreach (var fsw in _fsWatchers.Values)
                fsw.Dispose();
            _fsWatchers.Clear();

            foreach (var timer in _fsDebounceTimers.Values)
                timer.Dispose();
            _fsDebounceTimers.Clear();
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AutomationDbContext>();
            var enabledJobs = db.Jobs.Where(j => j.Enabled).ToList();
            foreach (var job in enabledJobs)
            {
                var triggers = db.Triggers.Where(t => t.JobId == job.Id).ToList();
                foreach (var trigger in triggers)
                {
                    ScheduleTrigger(job.Id, trigger);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reloading triggers");
        }
    }

    public void OnJobUpdated(string jobId)
    {
        UnscheduleJob(jobId);

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AutomationDbContext>();
            var job = db.Jobs.Find(jobId);
            if (job == null || !job.Enabled) return;

            var triggers = db.Triggers.Where(t => t.JobId == jobId).ToList();
            foreach (var trigger in triggers)
            {
                ScheduleTrigger(jobId, trigger);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating triggers for job {JobId}", jobId);
        }
    }

    public void OnJobDeleted(string jobId)
    {
        UnscheduleJob(jobId);
    }

    public void NotifyJobCompleted(string jobId, string result, SessionResult sessionResult)
    {
        ChainedJobCompleted?.Invoke(jobId, sessionResult);

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AutomationDbContext>();
            var chainedTriggers = db.Triggers
                .Where(t => t.Type == "Chained" && t.ChainedJobId == jobId && t.ChainedResult == result)
                .ToList();

            foreach (var trigger in chainedTriggers)
            {
                var chainedJob = db.Jobs.Find(trigger.JobId);
                if (chainedJob != null && chainedJob.Enabled)
                {
                    var chainedData = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["chainedJobResult"] = result
                    };
                    _ = FireJobAsync(trigger.JobId, "Chained", sessionResult.Context, chainedData);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error firing chained triggers for job {JobId}", jobId);
        }
    }

    private void ScheduleTrigger(string jobId, TriggerEntity trigger)
    {
        switch (trigger.Type)
        {
            case "Periodic":
                ScheduleCronTrigger(jobId, trigger.Id, trigger.ConfigJson.CronExpression);
                break;
            case "EventFileSystem":
                ScheduleFileSystemWatcher(jobId, trigger);
                break;
            case "OneTime":
                ScheduleOneTimeTrigger(jobId, trigger);
                break;
        }
    }

    private void UnscheduleJob(string jobId)
    {
        lock (_lock)
        {
            foreach (var triggerId in _cronTimers.Where(kvp => kvp.Value.JobId == jobId).Select(kvp => kvp.Key).ToList())
            {
                _cronTimers[triggerId].Timer.Dispose();
                _cronTimers.Remove(triggerId);
            }
            if (_fsWatchers.TryGetValue(jobId, out var fsw))
            {
                fsw.Dispose();
                _fsWatchers.Remove(jobId);
            }
            if (_fsDebounceTimers.TryGetValue(jobId, out var debounceTimer))
            {
                debounceTimer.Dispose();
                _fsDebounceTimers.Remove(jobId);
            }
        }
    }

    // ---- Periodic (Cron) ----

    private void ScheduleCronTrigger(string jobId, string triggerId, string? cronExpression)
    {
        if (string.IsNullOrWhiteSpace(cronExpression)) return;

        try
        {
            var expression = CronExpression.Parse(cronExpression, CronFormat.IncludeSeconds);
            var now = DateTime.UtcNow;
            var next = expression.GetNextOccurrence(now, TimeZoneInfo.Utc);
            if (next == null) return;

            ArmDueTimer(jobId, triggerId, next.Value, () => OnCronFired(jobId, triggerId));
            _logger.LogInformation("Scheduled cron for job {JobId}: next at {NextTime}", jobId, next.Value);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Invalid cron for job {JobId}: {Cron}", jobId, cronExpression);
        }
    }

    // Arms a timer for dueUtc. Delays beyond the Timer limit are re-armed in chunks, and the
    // callback only fires once UtcNow has reached dueUtc.
    private void ArmDueTimer(string jobId, string triggerId, DateTime dueUtc, Func<Task> onDue)
    {
        Timer? timer = null;
        timer = new Timer(_ => OnDueTimerElapsed(triggerId, timer, dueUtc, onDue), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        lock (_lock)
        {
            // Re-arming a trigger replaces and disposes its previous timer.
            if (_cronTimers.TryGetValue(triggerId, out var previous))
                previous.Timer.Dispose();
            _cronTimers[triggerId] = (jobId, timer);
            timer.Change(GetChunkedDelay(dueUtc), Timeout.InfiniteTimeSpan);
        }
    }

    private void OnDueTimerElapsed(string triggerId, Timer? timer, DateTime dueUtc, Func<Task> onDue)
    {
        lock (_lock)
        {
            // Stop if this timer was unscheduled or replaced in the meantime.
            if (!_cronTimers.TryGetValue(triggerId, out var current) || current.Timer != timer) return;

            if (DateTime.UtcNow < dueUtc)
            {
                timer!.Change(GetChunkedDelay(dueUtc), Timeout.InfiniteTimeSpan);
                return;
            }
        }

        _ = onDue();
    }

    private static TimeSpan GetChunkedDelay(DateTime dueUtc)
    {
        var remaining = dueUtc - DateTime.UtcNow;
        if (remaining.TotalMilliseconds <= 0) return TimeSpan.Zero;
        if (remaining.TotalMilliseconds > MaxTimerDelayMs) return TimeSpan.FromMilliseconds(MaxTimerDelayMs);
        return remaining;
    }

    private async Task OnCronFired(string jobId, string triggerId)
    {
        await FireJobAsync(jobId, "Periodic");

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AutomationDbContext>();
            var trigger = db.Triggers.FirstOrDefault(t => t.Id == triggerId && t.JobId == jobId && t.Type == "Periodic");
            if (trigger != null)
                ScheduleCronTrigger(jobId, trigger.Id, trigger.ConfigJson.CronExpression);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error rescheduling cron for job {JobId}", jobId);
        }
    }

    // ---- File System Watcher ----

    private void ScheduleFileSystemWatcher(string jobId, TriggerEntity trigger)
    {
        var path = trigger.ConfigJson.Path;
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            _logger.LogWarning("File watcher path invalid for job {JobId}: {Path}", jobId, path);
            return;
        }

        var changeTypes = trigger.ConfigJson.ChangeTypes;
        bool watchCreated = changeTypes == null || changeTypes.Count == 0 || changeTypes.Contains("Created", StringComparer.OrdinalIgnoreCase);
        bool watchChanged = changeTypes == null || changeTypes.Count == 0 || changeTypes.Contains("Changed", StringComparer.OrdinalIgnoreCase);
        bool watchDeleted = changeTypes == null || changeTypes.Count == 0 || changeTypes.Contains("Deleted", StringComparer.OrdinalIgnoreCase);
        bool watchRenamed = changeTypes == null || changeTypes.Count == 0 || changeTypes.Contains("Renamed", StringComparer.OrdinalIgnoreCase);

        try
        {
            var fsw = new FileSystemWatcher(path)
            {
                Filter = trigger.ConfigJson.Filter ?? "*.*",
                IncludeSubdirectories = false,
                EnableRaisingEvents = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
            };

            var cooldown = trigger.ConfigJson.CooldownSeconds ?? 10;

            if (watchCreated)
                fsw.Created += (_, e) => OnFileSystemEvent(jobId, cooldown, "Created", e.FullPath);
            if (watchChanged)
                fsw.Changed += (_, e) => OnFileSystemEvent(jobId, cooldown, "Changed", e.FullPath);
            if (watchDeleted)
                fsw.Deleted += (_, e) => OnFileSystemEvent(jobId, cooldown, "Deleted", e.FullPath);
            if (watchRenamed)
                fsw.Renamed += (_, e) => OnFileSystemEvent(jobId, cooldown, "Renamed", e.FullPath, e.OldFullPath);

            lock (_lock) { _fsWatchers[jobId] = fsw; }
            _logger.LogInformation("File watcher started for job {JobId} on {Path} (debounce {Cooldown}s)", jobId, path, cooldown);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating file watcher for job {JobId}", jobId);
        }
    }

    private void OnFileSystemEvent(string jobId, int cooldownSeconds, string changeType, string fullPath, string? oldFullPath = null)
    {
        lock (_lock)
        {
            if (!_fsChanges.TryGetValue(jobId, out var changes))
            {
                changes = new List<FileSystemChange>();
                _fsChanges[jobId] = changes;
            }

            var info = new FileInfo(fullPath);
            var change = new FileSystemChange
            {
                ChangeType = changeType,
                Name = Path.GetFileName(fullPath),
                FullPath = fullPath,
                IsDirectory = Directory.Exists(fullPath),
                SizeBytes = info.Exists ? info.Length : null,
                LastWriteTimeUtc = info.Exists ? info.LastWriteTimeUtc.ToString("O") : null
            };

            if (changeType == "Renamed")
            {
                change.OldFullPath = oldFullPath;
                change.OldName = oldFullPath != null ? Path.GetFileName(oldFullPath) : null;
                change.NewFullPath = fullPath;
                change.NewName = Path.GetFileName(fullPath);
            }

            changes.Add(change);
            if (changes.Count > MaxPendingFileSystemChanges)
                changes.RemoveRange(0, changes.Count - MaxPendingFileSystemChanges);

            var now = DateTime.UtcNow;
            // A new window starts when no debounce timer is pending for this job.
            if (!_fsDebounceTimers.ContainsKey(jobId))
                _fsWindowStartUtc[jobId] = now;
            var forcedAt = _fsWindowStartUtc[jobId] + MaxFileSystemDebounceWait;

            if (_fsDebounceTimers.TryGetValue(jobId, out var existing))
            {
                existing.Dispose();
                _fsDebounceTimers.Remove(jobId);
            }

            var wait = TimeSpan.FromSeconds(cooldownSeconds);
            var untilForced = forcedAt - now;
            if (untilForced < wait) wait = untilForced < TimeSpan.Zero ? TimeSpan.Zero : untilForced;

            var debounceTimer = new Timer(
                _ => FireFileSystemJob(jobId),
                null,
                wait,
                Timeout.InfiniteTimeSpan);

            _fsDebounceTimers[jobId] = debounceTimer;
            _logger.LogDebug("File system event debounced for job {JobId}; will fire after {Wait}s (cooldown {Cooldown}s, max wait {MaxWait}s)", jobId, wait.TotalSeconds, cooldownSeconds, MaxFileSystemDebounceWait.TotalSeconds);
        }
    }

    private void FireFileSystemJob(string jobId)
    {
        List<FileSystemChange>? changes = null;

        lock (_lock)
        {
            if (_fsDebounceTimers.ContainsKey(jobId))
                _fsDebounceTimers.Remove(jobId);

            if (_fsChanges.TryGetValue(jobId, out var pending))
            {
                changes = new List<FileSystemChange>(pending);
                _fsChanges.Remove(jobId);
            }
        }

        var triggerData = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["changesCount"] = changes?.Count ?? 0,
            ["filesCreatedList"] = changes?.Where(c => c.ChangeType == "Created").ToList() ?? new List<FileSystemChange>(),
            ["filesChangedList"] = changes?.Where(c => c.ChangeType == "Changed").ToList() ?? new List<FileSystemChange>(),
            ["filesDeletedList"] = changes?.Where(c => c.ChangeType == "Deleted").ToList() ?? new List<FileSystemChange>(),
            ["filesRenamedList"] = changes?.Where(c => c.ChangeType == "Renamed").ToList() ?? new List<FileSystemChange>()
        };

        _logger.LogInformation("File watcher debounce elapsed for job {JobId}", jobId);
        _ = FireJobAsync(jobId, "EventFileSystem", null, triggerData);
    }

    // ---- One-Time ----

    private void ScheduleOneTimeTrigger(string jobId, TriggerEntity trigger)
    {
        var runAtStr = trigger.ConfigJson.RunAt;
        if (string.IsNullOrWhiteSpace(runAtStr)) return;

        if (!DateTime.TryParse(runAtStr, out var runAt)) return;

        var delay = runAt.ToUniversalTime() - DateTime.UtcNow;
        if (delay.TotalMilliseconds < 0)
        {
            var policy = trigger.ConfigJson.MissedRunPolicy;
            if (policy == "FireOnRestart")
            {
                _logger.LogInformation("One-time trigger for job {JobId} was missed, firing now", jobId);
                _ = FireJobAsync(jobId, "OneTime");
            }
            else
            {
                _logger.LogInformation("One-time trigger for job {JobId} was missed, skipping", jobId);
            }
            return;
        }

        ArmDueTimer(jobId, trigger.Id, runAt.ToUniversalTime(), () => FireJobAsync(jobId, "OneTime"));
        _logger.LogInformation("Scheduled one-time trigger for job {JobId} at {Time}", jobId, runAt);
    }

    // ---- Core execution ----

    private async Task FireJobAsync(string jobId, string triggerType, SessionContext? upstreamContext = null, Dictionary<string, object?>? triggerData = null)
    {
        try
        {
            _logger.LogInformation("Trigger {Type} fired for job {JobId}", triggerType, jobId);
            using var scope = _scopeFactory.CreateScope();
            var jobRepo = scope.ServiceProvider.GetRequiredService<JobRepository>();
            var sessionRepo = scope.ServiceProvider.GetRequiredService<SessionRepository>();
            var jobRunner = scope.ServiceProvider.GetRequiredService<JobRunner>();
            var notificationService = scope.ServiceProvider.GetRequiredService<NotificationService>();

            var job = jobRepo.GetJob(jobId);
            if (job == null || !job.Enabled) return;

            var sessionId = Guid.NewGuid().ToString("N");
            var context = new SessionContext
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

            if (triggerData != null)
            {
                foreach (var kvp in triggerData)
                    context.Trigger[kvp.Key] = kvp.Value;
            }

            if (triggerType == "Chained" && upstreamContext != null)
            {
                context.Trigger["chainedContext"] = upstreamContext.DeepClone();
                context.Trigger["chainedJobId"] = upstreamContext.Session.JobId;
                context.Trigger["chainedJobName"] = upstreamContext.Session.JobName;
                context.Trigger["chainedSessionId"] = upstreamContext.Session.SessionId;
            }

            var sessionRecord = new SessionRecord
            {
                Id = sessionId,
                JobId = jobId,
                TriggerType = triggerType
            };
            sessionRepo.CreateSession(sessionRecord);
            var sessionResult = await jobRunner.ExecuteAsync(job, new TriggerInfo { TriggerType = triggerType }, context);
            sessionRepo.UpdateSession(sessionRecord.Id, sessionResult.Result, DateTime.UtcNow.ToString("O"), sessionResult.TaskLogs);

            notificationService.Send(job, sessionResult);
            NotifyJobCompleted(jobId, sessionResult.Result, sessionResult);
            if (job.DeleteAfterRun)
            {
                jobRepo.DeleteJob(jobId);
                OnJobDeleted(jobId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error executing {Type} trigger for job {JobId}", triggerType, jobId);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (var entry in _cronTimers.Values)
                entry.Timer.Dispose();
            _cronTimers.Clear();

            foreach (var fsw in _fsWatchers.Values)
                fsw.Dispose();
            _fsWatchers.Clear();

            foreach (var timer in _fsDebounceTimers.Values)
                timer.Dispose();
            _fsDebounceTimers.Clear();
        }
    }
}
