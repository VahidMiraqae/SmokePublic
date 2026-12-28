using System.IO;
using Microsoft.Extensions.Hosting;
using Smoke.Data;
using Smoke.Storage;

namespace Smoke.Services;

/// <summary>
/// Copies every workspace to <c>%LocalAppData%\Smoke\backups\&lt;workspace&gt;</c> once a day: the JSON files as they
/// are, and every SQLite database as a consistent <c>VACUUM INTO</c> copy. A workspace that is not in use is copied only
/// when something in it changed since its last copy.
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
            foreach (var id in Workspaces())
                if (Due(id)) Take(id, stoppingToken);
            try { await Task.Delay(CheckEvery, stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>
    /// The workspaces to copy, the one in use first. The Default one is always among them, even after the user deleted
    /// it: its root also holds what belongs to the PC - the list of workspaces and the sync passphrase.
    /// </summary>
    internal static List<string> Workspaces() =>
        new[] { DataWorkspaces.ActiveId, DataWorkspaces.DefaultId }.Concat(DataWorkspaces.All().Select(w => w.Id)).Distinct().ToList();

    private static string FolderOf(string id) => Snapshot.FolderFor(DataWorkspaces.LocalBasePath, id);

    /// <summary>The workspaces whose newest attempt made no copy, by name, with the reason.</summary>
    internal static List<(string Workspace, string Reason)> Failures()
    {
        var names = DataWorkspaces.All().ToDictionary(w => w.Id, w => w.Name);
        var failures = new List<(string, string)>();
        foreach (var id in Workspaces())
            if (Snapshot.LastFailure(FolderOf(id)) is { } failure)
                failures.Add((names.GetValueOrDefault(id, id),
                    failure.TryGetProperty("reason", out var reason) ? reason.GetString() ?? string.Empty : string.Empty));
        return failures;
    }

    /// <summary>
    /// True when the last completed snapshot is older than a day, or there never was one. A workspace that is not in use
    /// also has to hold something newer than its last copy: seven identical copies would push out the ones worth having.
    /// </summary>
    internal static bool Due(string id)
    {
        var folder = FolderOf(id);
        var last = Snapshot.LastRunUtc(folder);
        if (last is null) return true;
        if (DateTime.UtcNow - last.Value < TimeSpan.FromHours(20)) return false;
        if (id == DataWorkspaces.ActiveId) return true;
        // Measured from when the copy was started: what was written while it ran may not be in it.
        return Snapshot.Copies(folder) is not [var newest, ..]
            || Snapshot.ChangedSince(newest.TakenAt, Roots(id).Select(r => r.Dir), LeftOut(id), CacheFolders);
    }

    private static (string Label, string Dir)[] Roots(string id) =>
        [("local", DataWorkspaces.LocalRootFor(id)), ("roaming", DataWorkspaces.RoamingRootFor(id))];

    // The default workspace's folder holds every other workspace, and all of them sit inside the shared backups folder;
    // neither belongs in a copy of one workspace.
    private static List<string> LeftOut(string id)
    {
        var skip = new List<string> { Path.Combine(DataWorkspaces.LocalBasePath, "backups") };
        if (id == DataWorkspaces.DefaultId) skip.Add(Path.Combine(DataWorkspaces.LocalBasePath, "workspaces"));
        return skip;
    }

    internal static void Take(string id, CancellationToken cancel)
    {
        // Outside the try: an attempt that failed still has to be recorded where the copies live.
        var folder = FolderOf(id);
        string? completed = null; // set once a copy exists, so a later slip in this method is not reported as one
        try
        {
            if (!EnoughSpace(folder)) return;

            var skip = LeftOut(id);
            var result = Snapshot.Take(folder, Roots(id), Keep, skip, CacheFolders, cancel);
            completed = result.Folder;

            // A database that has lost pages is worth saying out loud; the app otherwise keeps writing into it.
            var damaged = Snapshot.UnreadableDatabases(DataWorkspaces.LocalRootFor(id), skip, CacheFolders).ToList();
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
