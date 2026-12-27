using System.IO;
using Microsoft.Extensions.Hosting;
using Smoke.Data;
using Smoke.Storage;

namespace Smoke.Services;

/// <summary>
/// Copies the active workspace to <c>%LocalAppData%\Smoke\backups\&lt;workspace&gt;</c> once a day: the JSON files as
/// they are, and every SQLite database as a consistent <c>VACUUM INTO</c> copy.
///
/// Everything in Smoke exists once - one JSON file, one SQLite file, one folder of files - and only the sections the
/// user connects to GitHub have a second copy anywhere. Hoster apps, Jira settings, automation history, netdata
/// samples and the notes are lost outright by a bad write, a bad migration or a failing disk.
/// </summary>
/// <remarks>
/// The copies live beside the workspaces, never inside one, so deleting a workspace does not delete the copies that
/// would let it be rebuilt, and one workspace's copies are not copied again by the next workspace's run. The last run
/// is written to a file rather than remembered in memory: Smoke is restarted by a workspace switch, by publishing and
/// by a crash, and a schedule measured from process start would never reach its second tick on a machine that is
/// rebooted daily.
/// </remarks>
public sealed class WorkspaceSnapshot : BackgroundService
{
    private static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(30);

    /// <summary>How many daily copies of a workspace are kept.</summary>
    private const int Keep = 7;

    /// <summary>Snapshot when this much space is free on the drive; below it, copying is the wrong thing to do.</summary>
    private const long MinFreeBytes = 1L * 1024 * 1024 * 1024;

    /// <summary>
    /// Smoke's own regenerable caches: rebuilt from the real files, so copying them costs disk and protects nothing.
    /// WebView2 is the shared browser profile behind the top bar and search window, and it lives at the workspace
    /// root, so it would otherwise be the largest thing in every copy.
    /// </summary>
    private static readonly string[] CacheFolders = ["gallery-thumbs", "Hosts", "WebView2"];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(FirstCheck, stoppingToken); } catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (Due(Folder())) Take(stoppingToken);
            try { await Task.Delay(CheckEvery, stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }

    private static string Folder() =>
        Snapshot.FolderFor(DataWorkspaces.LocalBasePath, DataWorkspaces.ActiveId);

    /// <summary>True when the last completed snapshot is older than a day, or there never was one.</summary>
    private static bool Due(string folder)
    {
        var last = Snapshot.LastRunUtc(folder);
        return last is null || DateTime.UtcNow - last.Value >= TimeSpan.FromHours(20);
    }

    private static void Take(CancellationToken cancel)
    {
        // Outside the try: an attempt that failed still has to be recorded where the copies live.
        var folder = Folder();
        string? completed = null; // set once a copy exists, so a later slip in this method is not reported as one
        try
        {
            if (!EnoughSpace(folder)) return;

            // The default workspace's folder holds every other workspace, and all of them sit inside the shared
            // backups folder; neither belongs in a copy of one workspace.
            var local = DataWorkspaces.LocalRoot;
            var skip = new List<string> { Path.Combine(DataWorkspaces.LocalBasePath, "backups") };
            if (string.Equals(local, DataWorkspaces.LocalBasePath, StringComparison.OrdinalIgnoreCase))
                skip.Add(Path.Combine(DataWorkspaces.LocalBasePath, "workspaces"));

            var result = Snapshot.Take(folder, new[] { ("local", local), ("roaming", DataWorkspaces.RoamingRoot) },
                Keep, skip, CacheFolders, cancel);
            completed = result.Folder;

            // A database that has lost pages is worth saying out loud; the app otherwise keeps writing into it.
            var damaged = Snapshot.UnreadableDatabases(local, skip, CacheFolders).ToList();
            if (damaged.Count > 0) ErrorLog.Write("WorkspaceSnapshot", "databases that do not pass quick_check: " + string.Join("; ", damaged));

            if (result.UnreadableDatabases.Count > 0)
                ErrorLog.Write("WorkspaceSnapshot", "left out of this snapshot: " + string.Join("; ", result.UnreadableDatabases));
            if (result.Skipped.Count > 0)
                ErrorLog.Write("WorkspaceSnapshot", $"{result.Skipped.Count} file(s) could not be read: {string.Join(", ", result.Skipped.Take(10))}");

            // Written last, and only for a copy that finished: it is both the schedule's memory and what the app
            // shows as "the last copy". The memory of a failed attempt goes with it.
            Snapshot.WriteMarker(folder, result.Folder, result.UnreadableDatabases.Count, result.Skipped.Count);
            Snapshot.ClearFailure(folder);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            ErrorLog.Write("WorkspaceSnapshot", ex);
            // The copy folders say nothing about an attempt that produced no copy, so the page would keep showing the
            // last good one - or none at all - while the schedule went on retrying every half hour. Named where the
            // copies are, the failure is something the user can be told. A run that already has a copy says nothing:
            // what failed there was a note after the copy, not the copy.
            if (completed is null)
                try { Snapshot.WriteFailure(folder, "the copy did not finish", ex); } catch (Exception inner) { ErrorLog.Write("WorkspaceSnapshot", inner); }
        }
    }

    private static bool EnoughSpace(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            if (string.IsNullOrEmpty(root)) return true;
            if (new DriveInfo(root).AvailableFreeSpace >= MinFreeBytes) return true;
            var reason = $"only {new DriveInfo(root).AvailableFreeSpace / (1024 * 1024)} MB free on {root}";
            ErrorLog.Write("WorkspaceSnapshot", "skipped: " + reason);
            try { Snapshot.WriteFailure(folder, reason); } catch (Exception inner) { ErrorLog.Write("WorkspaceSnapshot", inner); }
            return false;
        }
        catch (Exception)
        {
            return true; // a drive we cannot inspect should not stop the backup itself
        }
    }
}
