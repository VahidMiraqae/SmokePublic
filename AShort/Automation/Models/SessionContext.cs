using System.Text.Json;

namespace AutomationService.Models;

/// <summary>
/// Memory-only session-scoped data available to tasks, notifications, and chained triggers.
/// </summary>
public class SessionContext
{
    public SessionMetadata Session { get; set; } = new();
    public Dictionary<string, object?> Trigger { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Dictionary<string, object?>> TaskOutputs { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public SessionContext DeepClone()
    {
        return JsonSerializer.Deserialize<SessionContext>(JsonSerializer.Serialize(this)) ?? new SessionContext();
    }
}

public class SessionMetadata
{
    public string SessionId { get; set; } = string.Empty;
    public string JobId { get; set; } = string.Empty;
    public string JobName { get; set; } = string.Empty;
    public string StartedAtUtc { get; set; } = string.Empty;
    public string TriggerType { get; set; } = "Manual";
}

public class FileSystemChange
{
    public string ChangeType { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public bool IsDirectory { get; set; }
    public long? SizeBytes { get; set; }
    public string? LastWriteTimeUtc { get; set; }
    public string? OldName { get; set; }
    public string? OldFullPath { get; set; }
    public string? NewName { get; set; }
    public string? NewFullPath { get; set; }
}
