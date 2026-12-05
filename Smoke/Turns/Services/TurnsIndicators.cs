using Microsoft.Extensions.Hosting;
using Smoke.Services;
using Smoke.Turns.Core;

namespace Smoke.Turns.Services;

/// <summary>
/// Shows whose turn it is on the top bar: one indicator per active rotation, labelled with the rotation name and
/// the name of the person holding the turn. Paused rotations and rotations that were deleted lose their indicator.
/// Runs in the host, so it works while the Smoke page is closed. Clicking it opens the Turns page.
/// </summary>
public sealed class TurnsIndicators : BackgroundService
{
    public const string Owner = "turns";
    private const int MaxValueLength = 12;
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(15);

    private readonly TurnsManager _turns;

    // Indicator key -> what it last showed. Only changes are sent to the top bar.
    private readonly Dictionary<string, string> _shown = new();

    public TurnsIndicators(TurnsManager turns) => _turns = turns;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period);
        do
        {
            try
            {
                Refresh();
            }
            catch (Exception ex)
            {
                // Try again on the next tick; the log shows why it failed.
                ErrorLog.WriteOnce("turns indicators", ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private void Refresh()
    {
        var view = _turns.GetView();
        var seen = new HashSet<string>();

        foreach (var rotation in view.Rotations)
        {
            var holder = view.People.FirstOrDefault(p => p.Id == rotation.HolderId)?.Name;
            if (rotation.Paused || holder is null) continue;

            var key = $"{Owner}.{rotation.Id}";
            seen.Add(key);
            var label = $"{rotation.Name}: {holder}";
            var severity = rotation.Overdue ? TopBarSeverity.Warn : TopBarSeverity.Info;
            var signature = $"{label}|{severity}";
            if (_shown.TryGetValue(key, out var last) && last == signature) continue;

            TopBarStore.Set(new TopBarIndicator(
                Key: key,
                Owner: Owner,
                Shape: TopBarShape.Circle,
                Severity: severity,
                Motion: TopBarMotion.Steady,
                Label: label,
                Detail: rotation.Overdue ? "Turn is overdue" : null,
                Route: "/turns",
                ExpiresAt: null,
                UpdatedAt: DateTime.Now,
                Value: Short(holder),
                Initials: Initials(holder)));
            _shown[key] = signature;
        }

        foreach (var key in _shown.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _shown.Remove(key);
            TopBarStore.Remove(key);
        }
    }

    // The vertical top bar shows initials, since a name does not fit its width.
    private static string Initials(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0])));

    private static string Short(string name) =>
        name.Length <= MaxValueLength ? name : name[..(MaxValueLength - 1)] + "…";
}
