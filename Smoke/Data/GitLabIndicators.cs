using System.Globalization;
using System.Windows.Threading;
using Smoke.Services;

namespace Smoke.Data;

/// <summary>
/// Keeps one top bar indicator on the GitLab section: the number of open merge requests assigned to the user.
/// Runs in the host, so it works while the Smoke page is closed. The indicator is removed when the Vault entry
/// is missing or GitLab cannot be reached.
/// </summary>
public static class GitLabIndicators
{
    private const string Key = "gitlab.mrs";
    // Merge request glyph on a 24 x 24 grid, drawn as a line of LineWidth with round ends (two nodes and a merge curve).
    private const string MergeIcon = "M3 6 A3 3 0 1 0 9 6 A3 3 0 1 0 3 6 Z M15 18 A3 3 0 1 0 21 18 A3 3 0 1 0 15 18 Z M6 21 V9 A9 9 0 0 0 15 18";
    private const double LineWidth = 2.4;
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(1);
    private static DispatcherTimer? _timer;
    private static bool _busy;
    // What the indicator last showed. Null when it is not on the top bar.
    private static string? _shown;

    /// <summary>Call on the UI thread.</summary>
    public static void Start()
    {
        _timer = new DispatcherTimer { Interval = Every };
        _timer.Tick += (_, _) => _ = Tick();
        _timer.Start();
        _ = Tick();
    }

    private static async Task Tick()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var r = await GitLabClient.FetchAsync();
            Show(r.AssignedTotal);
        }
        catch (InvalidOperationException)
        {
            // Not set up yet (no Vault entry). Nothing to show, and nothing to log.
            Remove();
        }
        catch (Exception ex)
        {
            Remove();
            ErrorLog.WriteOnce("gitlab indicator", ex);
        }
        finally
        {
            _busy = false;
        }
    }

    private static void Show(int count)
    {
        // No merge requests assigned: nothing to show on the top bar.
        if (count <= 0)
        {
            Remove();
            return;
        }

        var signature = count.ToString(CultureInfo.InvariantCulture);
        if (_shown == signature) return;

        TopBarStore.Set(new TopBarIndicator(
            Key: Key,
            Owner: "gitlab",
            Shape: TopBarShape.Triangle,
            Severity: TopBarSeverity.Info,
            Motion: TopBarMotion.Steady,
            Label: count == 1 ? "1 merge request assigned to you" : $"{signature} merge requests assigned to you",
            Detail: "GitLab",
            Route: "/gitlab",
            ExpiresAt: null,
            UpdatedAt: DateTime.Now,
            Icon: MergeIcon,
            IconStroke: LineWidth,
            Badge: signature));
        _shown = signature;
    }

    private static void Remove()
    {
        if (_shown is null) return;
        TopBarStore.Remove(Key);
        _shown = null;
    }
}
