namespace Smoke.Services;

/// <summary>One thing that went wrong or waits for the user: what the top bar and the dock show for it.</summary>
public sealed record Attention(string Owner, TopBarSeverity Severity, int Count, string Label, string? Detail, string Route, string Icon);

/// <summary>Turns the state of Smoke's sections into icons. No stores and no clock in here, so the rules can be tested on their own.</summary>
public static class AttentionRules
{
    // Line icons on a 24 x 24 grid.
    private const string BoltIcon = "M13 2 L4 14 H11 L10 22 L20 10 H13 Z";
    private const string SyncIcon = "M3 12 A9 9 0 0 1 18 5.3 L21 8 M21 3 V8 H16 M21 12 A9 9 0 0 1 6 18.7 L3 16 M3 21 V16 H8";
    private const string BoxIcon = "M3 4 H21 V8 H3 Z M5 8 V20 H19 V8 M10 12 H14";
    private const string TickIcon = "M4 12 L9 17 L20 6";
    private const string BubbleIcon = "M4 4 H20 V16 H9 L4 21 Z";

    private const int NamesShown = 5;

    /// <summary>A sync that failed only for a moment, such as without a network, is not worth an icon.</summary>
    public static readonly TimeSpan SyncPatience = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The jobs whose last finished run failed. A run in progress has no result yet, so a job that failed before stays
    /// in the list until a run succeeds. <paramref name="before"/> is the previous answer, by job id.
    /// </summary>
    public static Dictionary<string, string> FailedJobs(IEnumerable<(string Id, string Name, string? Status)> enabledJobs, IReadOnlyDictionary<string, string> before) =>
        enabledJobs.Where(j => j.Status is "Failure" or "Failed" || (j.Status is null && before.ContainsKey(j.Id)))
            .ToDictionary(j => j.Id, j => j.Name);

    public static Attention? Jobs(IReadOnlyCollection<string> failed) => failed.Count == 0 ? null
        : new("automation", TopBarSeverity.Alert, failed.Count, Count(failed.Count, "automation job failed", "automation jobs failed"), Names(failed), "/automation", BoltIcon);

    /// <summary>Sections changed on both sides need a choice at once; an error counts only after it lasted.</summary>
    public static Attention? Sync(string? error, TimeSpan errorFor, int conflicts)
    {
        if (error is not null && errorFor >= SyncPatience)
            return new("sync", TopBarSeverity.Alert, 1, "GitHub sync does not work", error, "/backup", SyncIcon);
        return conflicts == 0 ? null
            : new("sync", TopBarSeverity.Warn, conflicts, Count(conflicts, "section changed on both sides", "sections changed on both sides"),
                "GitHub sync waits for you to pick a side", "/backup", SyncIcon);
    }

    public static Attention? Backups(IReadOnlyCollection<(string Workspace, string Reason)> failed) => failed.Count == 0 ? null
        : new("backup", TopBarSeverity.Alert, failed.Count, "The last backup failed", Names(failed.Select(f => $"{f.Workspace}: {f.Reason}")), "/backup", BoxIcon);

    public static Attention? Todos(IReadOnlyCollection<string> due) => due.Count == 0 ? null
        : new("todos", TopBarSeverity.Warn, due.Count, Count(due.Count, "todo is due", "todos are due"), Names(due), "/todos", TickIcon);

    public static Attention? Messages(IReadOnlyCollection<(string From, int Unread)> threads)
    {
        var unread = threads.Sum(t => t.Unread);
        return unread == 0 ? null
            : new("messages", TopBarSeverity.Info, unread, Count(unread, "unread message", "unread messages"),
                Names(threads.Where(t => t.Unread > 0).Select(t => t.From)), "/messages", BubbleIcon);
    }

    private static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    private static string Names(IEnumerable<string> names)
    {
        var all = names.ToList();
        var shown = string.Join("\n", all.Take(NamesShown).Select(n => n.Length > 80 ? n[..79] + "\u2026" : n));
        return all.Count > NamesShown ? $"{shown}\nand {all.Count - NamesShown} more" : shown;
    }
}
