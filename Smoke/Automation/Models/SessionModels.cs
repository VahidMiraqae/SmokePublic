namespace AutomationService.Models;

public class SessionRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string JobId { get; set; } = string.Empty;
    public string StartTime { get; set; } = DateTime.UtcNow.ToString("O");
    public string? EndTime { get; set; }
    public string? Result { get; set; }
    public string TriggerType { get; set; } = string.Empty;
    public string? TriggerConfig { get; set; }
}

public class TaskLogRecord
{
    public int Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string TaskId { get; set; } = string.Empty;
    public string TaskName { get; set; } = string.Empty;
    public string StartTime { get; set; } = string.Empty;
    public string? EndTime { get; set; }
    public string? Result { get; set; }
    public int? ExitCode { get; set; }
    public string? StdOut { get; set; }
    public string? StdErr { get; set; }
    public int OrderInSession { get; set; }
    public Dictionary<string, object?>? Outputs { get; set; }
}

public class SessionResult
{
    public string SessionId { get; set; } = string.Empty;
    public string Result { get; set; } = "Success";
    public List<TaskLogRecord> TaskLogs { get; set; } = new();
    public SessionContext Context { get; set; } = new();
}

public class SessionSummary
{
    public string SessionId { get; set; } = string.Empty;
    public string JobId { get; set; } = string.Empty;
    public string JobName { get; set; } = string.Empty;
    public string StartTime { get; set; } = string.Empty;
    public string? EndTime { get; set; }
    public string? Result { get; set; }
    public string TriggerType { get; set; } = string.Empty;
}

public class SessionDetail
{
    public string SessionId { get; set; } = string.Empty;
    public string JobId { get; set; } = string.Empty;
    public string JobName { get; set; } = string.Empty;
    public string StartTime { get; set; } = string.Empty;
    public string? EndTime { get; set; }
    public string? Result { get; set; }
    public string TriggerType { get; set; } = string.Empty;
    public List<TaskLogRecord> Tasks { get; set; } = new();
}

public class JobSummary
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public string? LastRunStatus { get; set; }
    public string? LastRunTime { get; set; }
    public string? NextRunTime { get; set; }
    public int TaskCount { get; set; }
    // Parallel groups only (execution mode other than Sequential): how many steps run side by side.
    public int GroupCount { get; set; }
    // Workflows are jobs started by hand: triggers stay empty, so the UI can tell
    // a workflow apart from a scheduled job without a second table.
    public int TriggerCount { get; set; }
}

public class TaskResult
{
    public bool Success { get; set; }
    public int ExitCode { get; set; }
    public string StdOut { get; set; } = string.Empty;
    public string StdErr { get; set; } = string.Empty;
    public Dictionary<string, object?>? Outputs { get; set; }
}

public class TriggerInfo
{
    public string TriggerType { get; set; } = "Manual";
    public string? TriggerConfig { get; set; }
}
