using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Smoke.Sync;

namespace Smoke.Data;

/// <summary>One thing that can travel between workspaces: a stored item, named by its key, with what Smoke calls it.</summary>
public sealed record TransferItem(string Key, string Label, string Description, bool InSource, bool InTarget, long Bytes);

/// <summary>
/// Copies or moves stored items between data workspaces (issue #15). A workspace is a folder, and each stored item is
/// a JSON file inside it, so moving an item is moving that file. Only the workspace in use is written into: Smoke reads
/// its own files when it starts, so a transfer ends with a restart.
/// </summary>
public static class WorkspaceTransfer
{
    /// <summary>
    /// The two items the user notices most are stored at the workspace root instead of in the data folder, and each
    /// is more than one file. Their images are inside notes.json as data URLs, so they travel with it.
    /// </summary>
    private static readonly string[] RootSections = ["notes", "shortcuts"];

    /// <summary>
    /// The sync settings name one workspace's link to GitHub, and the gallery's settings name folders on this PC, so
    /// neither belongs in another workspace.
    /// </summary>
    private static bool Transferable(string key) => key != DataSync.ConfigKey && !DataSync.LocalOnly(key);

    private static string RootFor(string id) => DataWorkspaces.LocalRootFor(id);

    private static string DirFor(string id) => Path.Combine(RootFor(id), "data");

    /// <summary>The files one item is stored in, relative to the workspace folder.</summary>
    private static string[] FilesFor(string key) => key switch
    {
        "notes" => ["notes.json", "notes-deleted.json"],
        "shortcuts" => ["shortcuts.json", "shortcut-folders.json"],
        _ => [Path.Combine("data", key + ".json")],
    };

    private static bool IsRootSection(string key) => RootSections.Contains(key, StringComparer.OrdinalIgnoreCase);

    /// <summary>Every stored item either workspace has, with what Smoke calls it and where it exists today.</summary>
    public static List<TransferItem> Items(string fromId)
    {
        var from = Require(fromId);
        var to = DataWorkspaces.ActiveId;

        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in RootSections) keys.Add(section);
        foreach (var dir in new[] { DirFor(from), DirFor(to) })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                var key = Path.GetFileNameWithoutExtension(file);
                if (Transferable(key) && IsFileName(key)) seen.Add(key);
            }
        }
        keys.AddRange(seen);
        keys.Sort(StringComparer.OrdinalIgnoreCase);

        return keys.Select(key =>
        {
            var (label, description) = DataSync.Describe(key);
            var source = SizeOf(RootFor(from), key, out bool inSource);
            _ = SizeOf(RootFor(to), key, out bool inTarget);
            return new TransferItem(key, label, description, inSource, inTarget, source);
        }).ToList();
    }

    /// <summary>Copies the chosen items into the workspace in use, replacing what is there. Moving also removes them from the other one.</summary>
    public static int Transfer(string fromId, IReadOnlyList<string> keys, bool move)
    {
        var from = Require(fromId);
        var to = DataWorkspaces.ActiveId;

        int done = 0;
        foreach (var key in keys.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Transferable(key)) continue;
            if (!IsRootSection(key) && !IsFileName(key)) continue;
            if (!AnyFile(from, key)) continue;

            // A stored page goes through KvStore, which keeps its in-memory copy current. Writing the file straight
            // would let an open page, or a timer that saves, write its old copy back over what was just brought in.
            if (IsRootSection(key)) CopyFiles(from, to, key, move);
            else PutFromSource(from, key, move);
            done++;
        }

        if (done == 0) throw new InvalidOperationException("Nothing was copied: that workspace does not hold those items.");
        return done;
    }

    private static void PutFromSource(string from, string key, bool move)
    {
        var source = Path.Combine(DirFor(from), key + ".json");
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(source));
            KvStore.Put(key, doc.RootElement.Clone());
            if (move) File.Delete(source);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or KvUnavailableException)
        {
            throw new InvalidOperationException($"{DataSync.Describe(key).Label} could not be copied: {ex.Message}");
        }
    }

    // Root stores (notes, shortcuts) belong to their own store classes, so they are copied as files; the restart that
    // follows a transfer is what makes the running app read them.
    private static void CopyFiles(string from, string to, string key, bool move)
    {
        try
        {
            foreach (var relative in FilesFor(key))
            {
                var source = Path.Combine(RootFor(from), relative);
                if (!File.Exists(source)) continue;
                var target = Path.Combine(RootFor(to), relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target, overwrite: true);
                if (move) File.Delete(source);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"{DataSync.Describe(key).Label} could not be copied: {ex.Message}");
        }
    }

    private static bool AnyFile(string workspaceId, string key) =>
        FilesFor(key).Any(f => File.Exists(Path.Combine(RootFor(workspaceId), f)));

    private static long SizeOf(string root, string key, out bool exists)
    {
        long bytes = 0;
        exists = false;
        foreach (var file in FilesFor(key))
        {
            var path = Path.Combine(root, file);
            if (!File.Exists(path)) continue;
            exists = true;
            bytes += new FileInfo(path).Length;
        }
        return bytes;
    }

    // A key is used as a file name, so it must not be able to reach outside the workspace folder.
    private static bool IsFileName(string key) =>
        key.Length is > 0 and <= 100 && key.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_');

    // Only this PC's own workspace folders can take part, so a caller cannot name any folder it likes.
    private static string Require(string id)
    {
        if (string.IsNullOrEmpty(id) || !DataWorkspaces.All().Any(w => w.Id == id))
            throw new InvalidOperationException("Unknown workspace.");
        return id;
    }
}
