using System.Text.Json;
using Smoke.Data;
using Smoke.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>What earns an icon in the top bar and the dock, and how long it stays.</summary>
public sealed class AttentionRulesTests
{
    private static Dictionary<string, string> Failed(Dictionary<string, string>? before, params (string, string, string?)[] jobs) =>
        AttentionRules.FailedJobs(jobs, before ?? []);

    [Fact]
    public void A_failed_job_stays_while_it_runs_again_and_leaves_when_it_succeeds()
    {
        var failed = Failed(null, ("a", "Copy", "Failure"), ("b", "Mail", "Success"), ("c", "New", null));
        Assert.Equal(["Copy"], failed.Values);

        failed = Failed(failed, ("a", "Copy", null), ("b", "Mail", null));
        Assert.Equal(["Copy"], failed.Values);

        Assert.Empty(Failed(failed, ("a", "Copy", "Success")));
        Assert.Empty(Failed(failed)); // deleted or turned off
    }

    [Fact]
    public void Nothing_wrong_and_nothing_waiting_means_no_icon()
    {
        Assert.Null(AttentionRules.Jobs([]));
        Assert.Null(AttentionRules.Sync(null, TimeSpan.Zero, 0));
        Assert.Null(AttentionRules.Backups([]));
        Assert.Null(AttentionRules.Todos([]));
        Assert.Null(AttentionRules.Messages([("Ann", 0)]));
    }

    [Fact]
    public void A_sync_error_counts_after_it_lasted_and_a_conflict_at_once()
    {
        Assert.Null(AttentionRules.Sync("offline", TimeSpan.FromMinutes(9), 0));
        var error = AttentionRules.Sync("offline", TimeSpan.FromMinutes(10), 2)!;
        Assert.Equal((TopBarSeverity.Alert, "offline"), (error.Severity, error.Detail));
        var conflict = AttentionRules.Sync("offline", TimeSpan.Zero, 2)!;
        Assert.Equal((TopBarSeverity.Warn, 2), (conflict.Severity, conflict.Count));
    }

    [Fact]
    public void The_label_counts_and_the_detail_names_only_the_first_few()
    {
        Assert.Equal("1 automation job failed", AttentionRules.Jobs(["Copy"])!.Label);
        var many = AttentionRules.Todos(Enumerable.Range(1, 7).Select(i => $"t{i}").ToList())!;
        Assert.Equal("7 todos are due", many.Label);
        Assert.Equal("t1\nt2\nt3\nt4\nt5\nand 2 more", many.Detail);
        var messages = AttentionRules.Messages([("Ann", 2), ("Bob", 0), ("Cem", 1)])!;
        Assert.Equal((3, "Ann\nCem"), (messages.Count, messages.Detail));
    }

    [Fact]
    public void An_announced_todo_is_still_due_until_it_is_done()
    {
        var list = JsonDocument.Parse("""
            [{"id":"1","text":"told","due":"2026-01-01T09:00","notified":true},
             {"id":"2","text":"done","due":"2026-01-01T09:00","done":true},
             {"id":"3","text":"later","due":"2026-01-03T09:00"},
             {"id":"4","text":"new","due":"2026-01-01T10:00"}]
            """).RootElement;
        var now = new DateTime(2026, 1, 2);
        Assert.Equal(["told", "new"], TodoReminderRules.Overdue(list, now).Select(d => d.Text));
        Assert.Equal(["new"], TodoReminderRules.Pick(list, now).Select(d => d.Text));
    }

    [Theory]
    [InlineData("clock")]
    [InlineData("automation")]
    [InlineData("sync")]
    [InlineData("backup")]
    [InlineData("todos")]
    [InlineData("messages")]
    public void Another_app_cannot_register_the_name_of_a_built_in_item(string name) => Assert.Null(TopBarOwners.Register(name));
}
