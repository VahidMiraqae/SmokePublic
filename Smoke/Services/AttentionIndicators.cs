using System.Diagnostics;
using AutomationService.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Smoke.Data;
using Smoke.Peers;
using Smoke.Sync;

namespace Smoke.Services;

/// <summary>
/// One icon each for failed automation jobs, a GitHub sync that does not work, a failed backup, due todos and unread
/// messages. An icon stays until its cause is gone. The user picks in Settings where each one is shown.
/// </summary>
public sealed class AttentionIndicators(IServiceScopeFactory scopes, DataSync sync, MessageStore messages) : BackgroundService
{
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(10);
    private const double LineWidth = 2.4;

    // What each owner last showed. Only changes are sent, so "Clear all" on the dock holds until something changes.
    private readonly Dictionary<string, Attention> _shown = [];
    private Dictionary<string, string> _failedJobs = [];
    private long? _syncFailingSince;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period);
        do
        {
            // Each on its own: one that cannot be read must not stop the others.
            Update("automation", Jobs);
            Update("sync", Sync);
            Update("backup", () => AttentionRules.Backups(WorkspaceSnapshot.Failures()));
            Update("todos", () => AttentionRules.Todos(TodoReminderRules.Overdue(KvStore.Get("smoke.todos").Value, DateTime.Now).Select(d => d.Text).ToList()));
            Update("messages", () => AttentionRules.Messages(messages.Threads().Select(t => (t.PeerName, t.Unread)).ToList()));
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private Attention? Jobs()
    {
        using var scope = scopes.CreateScope();
        var jobs = scope.ServiceProvider.GetRequiredService<AutomationDbContext>().Jobs.AsNoTracking()
            .Where(j => j.Enabled).Select(j => new { j.Id, j.Name, j.LastRunStatus }).ToList();
        _failedJobs = AttentionRules.FailedJobs(jobs.Select(j => (j.Id, j.Name, j.LastRunStatus)), _failedJobs);
        return AttentionRules.Jobs(_failedJobs.Values.Order(StringComparer.OrdinalIgnoreCase).ToList());
    }

    private Attention? Sync()
    {
        var error = sync.LastError;
        if (error is null) _syncFailingSince = null;
        else _syncFailingSince ??= Stopwatch.GetTimestamp();
        return AttentionRules.Sync(error, _syncFailingSince is { } since ? Stopwatch.GetElapsedTime(since) : TimeSpan.Zero, sync.Conflicts.Count);
    }

    private void Update(string owner, Func<Attention?> read)
    {
        try
        {
            var now = read();
            var before = _shown.GetValueOrDefault(owner);
            if (now == before) return;
            var key = owner + ".attention";
            if (now is null)
            {
                _shown.Remove(owner);
                TopBarStore.Remove(key);
                return;
            }
            _shown[owner] = now;
            TopBarStore.Set(new TopBarIndicator(
                Key: key,
                Owner: owner,
                Shape: TopBarShape.Circle,
                Severity: now.Severity,
                // It moves for a moment when there is more than before, not when some of it was dealt with.
                Motion: now.Count > (before?.Count ?? 0) ? TopBarMotion.Pulse : TopBarMotion.Steady,
                Label: now.Label,
                Detail: now.Detail,
                Route: now.Route,
                ExpiresAt: null,
                UpdatedAt: DateTime.Now,
                Icon: now.Icon,
                IconStroke: LineWidth,
                Badge: now.Count > 99 ? "99" : now.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        catch (Exception ex) { ErrorLog.WriteOnce(owner + " indicator", ex); } // tried again on the next tick
    }
}
