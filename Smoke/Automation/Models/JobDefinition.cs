namespace AutomationService.Models;

/// <summary>
/// A complete job definition including tasks, groups, triggers and notification settings.
/// Send this to POST /api/v1/jobs to create a new job. The server generates all IDs.
/// </summary>
public class JobDefinition
{
    /// <summary>Unique identifier (server-assigned, omit on create).</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Human-readable job name. Required.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>Whether the job is enabled. Disabled jobs ignore all triggers.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Tasks to execute, in order. At least one task is required.</summary>
    public List<TaskDefinition> Tasks { get; set; } = new();
    /// <summary>Groups of adjacent tasks (optional).</summary>
    public List<GroupDefinition> Groups { get; set; } = new();
    /// <summary>Triggers that cause this job to execute.</summary>
    public List<TriggerDefinition> Triggers { get; set; } = new();
    /// <summary>Notification settings for this job.</summary>
    public NotificationSettings Notifications { get; set; } = new();
    /// <summary>Delete the job itself after a run finishes (for one-off self-deleting jobs).</summary>
    public bool DeleteAfterRun { get; set; } = false;
}

/// <summary>
/// A single task within a job. Each task runs a command or script.
/// </summary>
public class TaskDefinition
{
    /// <summary>Unique identifier (server-assigned, omit on create).</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Display name for the task.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>Task type. Valid values: "RunCommand" or "RunPowerShellScript".</summary>
    public string Type { get; set; } = "RunCommand";
    /// <summary>Type-specific configuration.</summary>
    public TaskConfig Config { get; set; } = new();
    /// <summary>If true, failure stops the entire job. If false, failure is logged but the job continues.</summary>
    public bool Critical { get; set; } = true;
    /// <summary>Maximum execution time in seconds. 0 means no timeout.</summary>
    public int TimeoutSeconds { get; set; } = 0;
    /// <summary>Optional retry policy.</summary>
    public RetryPolicy? Retry { get; set; }
    /// <summary>1-based execution order within the job.</summary>
    public int Order { get; set; }
    /// <summary>Group ID this task belongs to, or null if ungrouped.</summary>
    public string? GroupId { get; set; }
}

/// <summary>
/// Type-specific configuration for a task.
/// For RunCommand: only "command" is required.
/// For RunPowerShellScript: set "scriptType" to "Inline" or "File", then "script" or "scriptFilePath".
/// </summary>
public class TaskConfig
{
    /// <summary>For RunCommand: the command line to execute (e.g. "net stop MyService").</summary>
    public string? Command { get; set; }
    /// <summary>For RunPowerShellScript: "Inline" or "File".</summary>
    public string? ScriptType { get; set; }
    /// <summary>For RunPowerShellScript (Inline): the PowerShell script text.</summary>
    public string? Script { get; set; }
    /// <summary>For RunPowerShellScript (File): path to the .ps1 file.</summary>
    public string? ScriptFilePath { get; set; }
    /// <summary>Optional arguments passed to the command or script.</summary>
    public string? Arguments { get; set; }
    /// <summary>Comma-separated list of exit codes that indicate success. Default is "0".</summary>
    public string? SuccessExitCodes { get; set; }
    /// <summary>Optional working directory for the process.</summary>
    public string? WorkingDirectory { get; set; }
    /// <summary>Named task outputs to publish into session context. JSON only in v1.</summary>
    public List<TaskOutputDeclaration>? Outputs { get; set; }
}

/// <summary>
/// Declares one output produced by a task's standard output.
/// </summary>
public class TaskOutputDeclaration
{
    /// <summary>Unique output name within the task.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>Currently only "json".</summary>
    public string Mode { get; set; } = "json";
}

/// <summary>
/// Retry policy for a task. If maxAttempts is 0, no retry is performed.
/// Each retry attempt gets the full timeout independently.
/// </summary>
public class RetryPolicy
{
    /// <summary>Maximum number of retry attempts after initial failure (0 = no retry).</summary>
    public int MaxAttempts { get; set; } = 0;
    /// <summary>Delay in seconds between retry attempts.</summary>
    public int DelaySeconds { get; set; } = 0;
}

/// <summary>
/// A group of adjacent tasks that share an execution mode.
/// </summary>
public class GroupDefinition
{
    /// <summary>Unique identifier (server-assigned).</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Execution mode: "Sequential" or "Parallel".</summary>
    public string ExecutionMode { get; set; } = "Sequential";
    /// <summary>Failure behavior for parallel groups: "FailFast" or "CollectFailures".</summary>
    public string FailureBehavior { get; set; } = "FailFast";
}

/// <summary>
/// A trigger that causes the job to execute.
/// </summary>
public class TriggerDefinition
{
    /// <summary>Unique identifier (server-assigned).</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Trigger type: "Periodic", "OneTime", "EventFileSystem", or "Chained".</summary>
    public string Type { get; set; } = "Manual";
    /// <summary>Type-specific trigger configuration.</summary>
    public TriggerConfig Config { get; set; } = new();
}

/// <summary>
/// Type-specific trigger configuration. Only the fields relevant to the trigger Type are used.
/// Cron expressions use 6-field Quartz format with seconds: "seconds minutes hours day month day-of-week".
/// Use "?" for day-of-week when you want day-of-month to control scheduling.
/// Examples: "0 * * * * ?" = every minute, "0 30 10 * * ?" = every day at 10:30, "0 0 9 * * 3" = every Tuesday at 9:00.
/// </summary>
public class TriggerConfig
{
    /// <summary>For Periodic: 6-field cron expression (seconds minutes hours day month day-of-week). Every minute: "0 * * * * ?".</summary>
    public string? CronExpression { get; set; }
    /// <summary>For Periodic: overlap handling. "Skip", "Queue", or "AllowConcurrent".</summary>
    public string? Overlap { get; set; }
    /// <summary>For EventFileSystem: folder path to watch.</summary>
    public string? Path { get; set; }
    /// <summary>For EventFileSystem: file filter (e.g. "*.csv"). Default: "*.*".</summary>
    public string? Filter { get; set; }
    /// <summary>For EventFileSystem: which change types to watch. Options: "Created", "Changed", "Deleted", "Renamed". Empty means all.</summary>
    public List<string>? ChangeTypes { get; set; }
    /// <summary>For EventFileSystem: minimum seconds between consecutive firings. Default: 10.</summary>
    public int? CooldownSeconds { get; set; }
    /// <summary>For Chained: ID of the job to watch for completion.</summary>
    public string? ChainedJobId { get; set; }
    /// <summary>For Chained: fire when the chained job ends with this result. "Success" or "Failure".</summary>
    public string? ChainedOnResult { get; set; }
    /// <summary>For OneTime: ISO 8601 UTC datetime when the job should run once.</summary>
    public string? RunAt { get; set; }
    /// <summary>For OneTime: what to do if the service was down at the scheduled time. "FireOnRestart" or "Skip".</summary>
    public string? MissedRunPolicy { get; set; }
}

/// <summary>
/// Notification settings for a job. Windows Toast notifications are always sent.
/// Set eventLog to true to also write to the Windows Event Log.
/// throttleSeconds: minimum interval between consecutive notifications for this job.
/// Set to 0 to disable throttling (receive every notification).
/// </summary>
public class NotificationSettings
{
    /// <summary>Send notification on job success.</summary>
    public bool OnSuccess { get; set; } = false;
    /// <summary>Send notification on job failure.</summary>
    public bool OnFailure { get; set; } = true;
    /// <summary>Minimum seconds between consecutive notifications. 0 = no throttling.</summary>
    public int ThrottleSeconds { get; set; } = 300;
    /// <summary>Optional success notification template.</summary>
    public string? SuccessText { get; set; }
    /// <summary>Optional failure notification template.</summary>
    public string? FailureText { get; set; }
    /// <summary>Also write to Windows Event Log (requires Administrator on first use to create the event source).</summary>
    public bool EventLog { get; set; } = false;
}
