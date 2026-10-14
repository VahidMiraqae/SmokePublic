using System;
using System.Collections.Generic;

namespace AShort.Jira.Models;

/// <summary>
/// Persisted Jira section state for AShort. The password is stored DPAPI-encrypted
/// (CurrentUser scope) rather than in plaintext, unlike GitMyWay's configs.json.
/// </summary>
public class JiraSettings
{
    public string? Host { get; set; }
    public string? Username { get; set; }

    /// <summary>Base64 DPAPI blob, or null when no password has been saved.</summary>
    public string? EncryptedPassword { get; set; }

    /// <summary>Keys of hidden grid columns. Null means the user never chose (defaults apply).</summary>
    public string[]? HiddenTaskColumns { get; set; }

    public List<SavedQuery> SavedQueries { get; set; } = new();

    /// <summary>Per-task time tracking, always for today only; older entries are dropped.</summary>
    public List<TimeEntry> TaskTimeEntries { get; set; } = new();
}

public class SavedQuery
{
    public string Name { get; set; } = string.Empty;
    public string Jql { get; set; } = string.Empty;
}

public class TimeEntry
{
    public string TaskId { get; set; } = string.Empty;

    /// <summary>Local date, "yyyy-MM-dd". Anything not matching today is dropped on load.</summary>
    public string Date { get; set; } = string.Empty;

    /// <summary>App-local daily stopwatch total in seconds.</summary>
    public double ElapsedSeconds { get; set; }

    public bool IsRunning { get; set; }
    public DateTime? RunningSinceUtc { get; set; }
}
