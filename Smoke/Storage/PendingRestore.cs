using System.IO;
using System.Text.Json;
using Smoke.Data;

namespace Smoke.Storage;

/// <summary>
/// The restore the Backup page asked for, kept between runs. A restore replaces the workspace's databases, and a running
/// Smoke holds them open, so the request can only be carried out at the start of the next run - which is why arming one
/// ends in a restart. It is a file beside the workspace's copies, not stored data: it has to be readable before any
/// store, including the one it would otherwise live in, has been opened.
/// </summary>
public static class PendingRestore
{
    /// <summary>A restore waiting for the next start.</summary>
    private const string PendingName = "restore-pending.json";

    /// <summary>A restore that was tried and failed. Never retried, so a broken copy cannot stop Smoke starting.</summary>
    private const string FailedName = "restore-failed.json";

    /// <summary>The folder that holds a workspace's copies and its restore markers.</summary>
    private static string Dir(string workspaceId) => Snapshot.FolderFor(DataWorkspaces.LocalBasePath, workspaceId);

    /// <summary>
    /// Notes that the next start must restore <paramref name="copyFolder"/> into <paramref name="workspaceId"/>. The
    /// folder has to be one of that workspace's own completed copies, so nothing outside them can be written over the
    /// live data, and no path the user typed can reach another workspace or another folder.
    /// </summary>
    public static void Arm(string workspaceId, string copyFolder)
    {
        if (string.IsNullOrWhiteSpace(copyFolder)) throw new ArgumentException("Choose a copy to restore.");

        var folder = Path.GetFullPath(copyFolder);
        var backups = Dir(workspaceId);
        if (!Snapshot.IsUnder(folder, backups))
            throw new InvalidOperationException("That folder is not one of this workspace's copies.");
        if (!Snapshot.Copies(backups).Any(c => string.Equals(Path.GetFullPath(c.Folder), folder, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("That folder is not a completed copy of this workspace.");

        JsonFile.WriteAtomic(Path.Combine(backups, PendingName),
            JsonSerializer.Serialize(new { copyFolder = folder, armedAtUtc = DateTime.UtcNow }));
    }

    /// <summary>The copy waiting for the workspace in use, or null when no restore is waiting.</summary>
    public static string? Peek() => Read(Path.Combine(Dir(DataWorkspaces.ActiveId), PendingName));

    /// <summary>
    /// Forgets the waiting restore. Called before the restore runs, so a start that fails halfway does not leave a
    /// marker that makes every later start try the same copy again.
    /// </summary>
    public static void Clear()
    {
        try { File.Delete(Path.Combine(Dir(DataWorkspaces.ActiveId), PendingName)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Records that this copy could not be restored, in place of the pending marker: the next start carries on with the
    /// data on disk instead of retrying. The aside folders the result named are the way back to what it replaced.
    /// </summary>
    public static void MarkFailed(string copyFolder)
    {
        Clear();
        JsonFile.WriteAtomic(Path.Combine(Dir(DataWorkspaces.ActiveId), FailedName),
            JsonSerializer.Serialize(new { copyFolder, failedAtUtc = DateTime.UtcNow }));
    }

    // null for a marker that is missing, unreadable or not JSON - a marker that cannot be read must not be guessed at.
    private static string? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.TryGetProperty("copyFolder", out var folder) ? folder.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
}
