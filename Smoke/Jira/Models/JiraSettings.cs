using System;
using System.Collections.Generic;

namespace Smoke.Jira.Models;

/// <summary>
/// Persisted Jira section state for Smoke. The password is stored DPAPI-encrypted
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

    /// <summary>Version of the column set this file was written against. Used to
    /// hide newly added columns once, without overriding later user choices.</summary>
    public int ColumnDefaultsVersion { get; set; }

    /// <summary>Custom fields discovered on this host, offered as optional columns.
    /// Seeded once per host alongside the colour palette.</summary>
    public List<CustomField> CustomFields { get; set; } = new();

    /// <summary>When CustomFields was last fetched (UTC). Null in older files; the catalog is refetched once it is older than a day.</summary>
    public DateTime? CustomFieldsFetchedAtUtc { get; set; }

    /// <summary>Column key to display-variant index, chosen by clicking a header.</summary>
    public Dictionary<string, int> ColumnViews { get; set; } = new();

    public List<SavedQuery> SavedQueries { get; set; } = new();

    /// <summary>Ids of tickets pinned to the bottom of the grid, in the order they
    /// were pinned. Kept across restarts and query changes; a pinned ticket the
    /// current JQL no longer returns simply has no row to pin.</summary>
    public List<string> PinnedTaskIds { get; set; } = new();

    /// <summary>Row data for the pinned tickets. The bar at the bottom can only draw what it
    /// has a row for, and an id alone is not a row: without this the pins come back empty
    /// after a restart, or stay empty for a ticket the current JQL no longer returns.</summary>
    public List<PinnedTask> PinnedTasks { get; set; } = new();

    /// <summary>The JQL currently in effect, so a restart resumes the same view.</summary>
    public string? JqlSearch { get; set; }

    /// <summary>Name of the saved query the user last picked, or null when the JQL
    /// was typed by hand.</summary>
    public string? SavedQueryName { get; set; }

    /// <summary>Per-task time tracking: today's entries plus the last few days (each entry carries its Date). Older ones are dropped.</summary>
    public List<TimeEntry> TaskTimeEntries { get; set; } = new();

    /// <summary>Last worklog description per issue key, offered again in the Log time dialog.</summary>
    public Dictionary<string, string> LastWorklogDescriptions { get; set; } = new();

    /// <summary>Status name → hex colour (#rrggbb). Seeded from the host's statuses
    /// the first time that host is connected, then user-editable.</summary>
    public Dictionary<string, string> StatusColors { get; set; } = new();

    /// <summary>Priority name → hex colour (#rrggbb). Seeded per host, user-editable.</summary>
    public Dictionary<string, string> PriorityColors { get; set; } = new();

    /// <summary>The host the palettes above were seeded from. When the user connects
    /// to a different host, both maps are re-seeded from that host's values.</summary>
    public string? ColorPaletteHost { get; set; }
}

public class CustomField
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Normalised schema type: user, userarray, array, date, number, string.</summary>
    public string Type { get; set; } = string.Empty;
}

public class SavedQuery
{
    public string Name { get; set; } = string.Empty;
    public string Jql { get; set; } = string.Empty;
}

/// <summary>What the pinned bar needs to draw a ticket the current results do not carry.</summary>
public class PinnedTask
{
    public string Id { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public string? Summary { get; set; }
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

    /// <summary>When the work not yet posted to Jira began: the first timer start since the
    /// last worklog, kept across stop/start. Null in older files; the worklog then falls back
    /// to "now minus the minutes logged".</summary>
    public DateTime? PendingSinceUtc { get; set; }

    /// <summary>Issue key and summary, so a past day can be shown without the issue being loaded.
    /// Null in older files.</summary>
    public string? Key { get; set; }
    public string? Summary { get; set; }
}
