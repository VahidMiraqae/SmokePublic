using AutomationService.Models;
using Microsoft.Extensions.Logging;

namespace AutomationService.Services;

public class JobRunner
{
    private readonly TaskExecutor _taskExecutor;
    private readonly LogWriter? _logWriter;
    private readonly ILogger<JobRunner> _logger;

    public JobRunner(TaskExecutor taskExecutor, ILogger<JobRunner> logger, LogWriter? logWriter = null)
    {
        _taskExecutor = taskExecutor;
        _logger = logger;
        _logWriter = logWriter;
    }

    /// <summary>
    /// Runs a job. <paramref name="onTaskFinished"/> is called for every task log as soon as that
    /// task is done, which is what lets a run be followed while it is still going; pass null to
    /// collect the logs only. It fires once per group, not per task inside a parallel group.
    /// </summary>
    public async Task<SessionResult> ExecuteAsync(
        JobDefinition job,
        TriggerInfo trigger,
        SessionContext? context = null,
        Action<TaskLogRecord>? onTaskFinished = null)
    {
        context ??= new SessionContext
        {
            Session = new SessionMetadata
            {
                SessionId = Guid.NewGuid().ToString("N"),
                JobId = job.Id,
                JobName = job.Name,
                StartedAtUtc = DateTime.UtcNow.ToString("O"),
                TriggerType = trigger.TriggerType
            },
            Trigger = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["type"] = trigger.TriggerType,
                ["triggeredAtUtc"] = DateTime.UtcNow.ToString("O")
            }
        };

        var result = new SessionResult { SessionId = context.Session.SessionId, Result = "Success", Context = context };
        int orderInSession = 0;

        // Every log goes through here so the caller sees it at the same moment the run does.
        void Record(TaskLogRecord log)
        {
            result.TaskLogs.Add(log);
            onTaskFinished?.Invoke(log);
        }

        var groups = BuildGroupOrder(job);

        foreach (var groupEntry in groups)
        {
            if (groupEntry.Group == null)
            {
                var task = groupEntry.Tasks[0];
                var taskLog = await ExecuteTaskWithRetry(task, orderInSession++, CancellationToken.None, context);
                Record(taskLog);
                PublishTaskOutputs(context, task, taskLog);
                if (task.Critical && taskLog.Result == "Failed")
                {
                    result.Result = "Failure";
                    SkipRemaining(groups, result, orderInSession);
                    return result;
                }
            }
            else if (groupEntry.Group.ExecutionMode == "Sequential")
            {
                foreach (var task in groupEntry.Tasks)
                {
                    var taskLog = await ExecuteTaskWithRetry(task, orderInSession++, CancellationToken.None, context);
                    Record(taskLog);
                    PublishTaskOutputs(context, task, taskLog);
                    if (task.Critical && taskLog.Result == "Failed")
                    {
                        result.Result = "Failure";
                        SkipRemaining(groups, result, orderInSession);
                        return result;
                    }
                }
            }
            else
            {
                var tasksInGroup = groupEntry.Tasks;
                var cts = new CancellationTokenSource();
                var runningTasks = new List<Task<TaskLogRecord>>();

                foreach (var task in tasksInGroup)
                {
                    runningTasks.Add(ExecuteTaskWithRetry(task, orderInSession++, cts.Token, context));
                }

                var logs = new List<TaskLogRecord>();
                bool criticalFailed = false;

                if (groupEntry.Group.FailureBehavior == "FailFast")
                {
                    while (runningTasks.Count > 0)
                    {
                        var completed = await Task.WhenAny(runningTasks);
                        runningTasks.Remove(completed);
                        var log = await completed;
                        logs.Add(log);
                        if (log.Result == "Failed")
                        {
                            var taskDef = tasksInGroup.First(t => t.Id == log.TaskId);
                            if (taskDef.Critical)
                            {
                                criticalFailed = true;
                                cts.Cancel();
                            }
                        }
                    }
                }
                else
                {
                    var allLogs = await Task.WhenAll(runningTasks);
                    logs.AddRange(allLogs);
                    criticalFailed = tasksInGroup.Zip(logs, (t, l) => t.Critical && l.Result == "Failed").Any(x => x);
                }

                foreach (var log in logs.OrderBy(l => l.OrderInSession))
                    Record(log);

                PublishParallelOutputs(context, logs);

                foreach (var task in tasksInGroup)
                {
                    if (!result.TaskLogs.Any(l => l.TaskId == task.Id))
                    {
                        Record(new TaskLogRecord
                        {
                            TaskId = task.Id,
                            TaskName = task.Name,
                            Result = "Skipped",
                            OrderInSession = orderInSession++
                        });
                    }
                }

                if (criticalFailed)
                {
                    result.Result = "Failure";
                    SkipRemaining(groups, result, orderInSession);
                    return result;
                }
            }
        }

        return result;
    }

    private async Task<TaskLogRecord> ExecuteTaskWithRetry(TaskDefinition task, int order, CancellationToken ct, SessionContext context)
    {
        var maxAttempts = (task.Retry?.MaxAttempts ?? 0) + 1;
        var delaySeconds = task.Retry?.DelaySeconds ?? 0;
        TaskResult? lastResult = null;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            if (ct.IsCancellationRequested)
                return CreateLog(task, "Skipped", order);

            var startTime = DateTime.UtcNow;
            TaskResult tr;
            try
            {
                using var timeoutCts = task.TimeoutSeconds > 0
                    ? new CancellationTokenSource(TimeSpan.FromSeconds(task.TimeoutSeconds))
                    : new CancellationTokenSource();
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
                tr = await _taskExecutor.ExecuteAsync(task, linkedCts.Token, context);
            }
            catch (Exception ex)
            {
                tr = new TaskResult { Success = false, StdErr = ex.Message };
            }

            lastResult = tr;
            _logWriter?.WriteTaskLog(context.Session.SessionId, task.Id, task.Name, tr.StdOut, tr.StdErr);

            if (tr.Success)
            {
                return new TaskLogRecord
                {
                    TaskId = task.Id,
                    TaskName = task.Name,
                    StartTime = startTime.ToString("O"),
                    EndTime = DateTime.UtcNow.ToString("O"),
                    Result = "Success",
                    ExitCode = tr.ExitCode,
                    StdOut = tr.StdOut,
                    StdErr = tr.StdErr,
                    OrderInSession = order,
                    Outputs = tr.Outputs
                };
            }

            if (attempt < maxAttempts - 1 && delaySeconds > 0)
                await Task.Delay(delaySeconds * 1000, ct);
        }

        return new TaskLogRecord
        {
            TaskId = task.Id,
            TaskName = task.Name,
            StartTime = DateTime.UtcNow.ToString("O"),
            EndTime = DateTime.UtcNow.ToString("O"),
            Result = "Failed",
            ExitCode = lastResult?.ExitCode,
            StdOut = lastResult?.StdOut,
            StdErr = lastResult?.StdErr,
            OrderInSession = order
        };
    }

    private TaskLogRecord CreateLog(TaskDefinition task, string result, int order)
    {
        return new TaskLogRecord
        {
            TaskId = task.Id,
            TaskName = task.Name,
            StartTime = DateTime.UtcNow.ToString("O"),
            EndTime = DateTime.UtcNow.ToString("O"),
            Result = result,
            OrderInSession = order
        };
    }

    private List<GroupEntry> BuildGroupOrder(JobDefinition job)
    {
        var entries = new List<GroupEntry>();
        var taskList = job.Tasks.OrderBy(t => t.Order).ToList();
        var processedGroupIds = new HashSet<string>();

        int i = 0;
        while (i < taskList.Count)
        {
            var task = taskList[i];
            if (task.GroupId != null && !processedGroupIds.Contains(task.GroupId))
            {
                var group = job.Groups.FirstOrDefault(g => g.Id == task.GroupId);
                // A task that points at a group this job does not have must not be treated as a
                // group: a null Group makes the walk above run only Tasks[0], so every other task
                // sharing the id would be skipped without a trace. Run each of them on its own.
                if (group == null)
                {
                    entries.Add(new GroupEntry { Group = null, Tasks = new List<TaskDefinition> { task } });
                    i++;
                }
                else
                {
                    var groupTasks = taskList.Where(t => t.GroupId == task.GroupId).OrderBy(t => t.Order).ToList();
                    entries.Add(new GroupEntry { Group = group, Tasks = groupTasks });
                    processedGroupIds.Add(task.GroupId);
                    i += groupTasks.Count;
                }
            }
            else if (task.GroupId == null)
            {
                entries.Add(new GroupEntry { Group = null, Tasks = new List<TaskDefinition> { task } });
                i++;
            }
            else
            {
                i++;
            }
        }
        return entries;
    }

    private static void PublishTaskOutputs(SessionContext context, TaskDefinition task, TaskLogRecord taskLog)
    {
        if (taskLog.Result == "Success" && taskLog.Outputs != null)
            context.TaskOutputs[task.Name] = taskLog.Outputs;
    }

    private static void PublishParallelOutputs(SessionContext context, List<TaskLogRecord> logs)
    {
        foreach (var log in logs)
        {
            if (log.Result == "Success" && log.Outputs != null)
                context.TaskOutputs[log.TaskName] = log.Outputs;
        }
    }

    private void SkipRemaining(List<GroupEntry> groups, SessionResult result, int orderInSession)
    {
        var executedTaskIds = new HashSet<string>(result.TaskLogs.Select(l => l.TaskId));
        foreach (var entry in groups)
        {
            foreach (var task in entry.Tasks)
            {
                if (!executedTaskIds.Contains(task.Id))
                {
                    result.TaskLogs.Add(new TaskLogRecord
                    {
                        TaskId = task.Id,
                        TaskName = task.Name,
                        Result = "Skipped",
                        OrderInSession = orderInSession++
                    });
                }
            }
        }
    }

    private class GroupEntry
    {
        public GroupDefinition? Group { get; set; }
        public List<TaskDefinition> Tasks { get; set; } = new();
    }
}
