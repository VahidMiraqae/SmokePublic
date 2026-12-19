using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Smoke.Storage;
using Smoke.Sync;

namespace Smoke.Data;

/// <summary>One thing that can travel between workspaces: a stored item, named by its key, with what Smoke calls it.</summary>
public sealed record TransferItem(string Key, string Label, string Description, bool InSource, bool InTarget, long Bytes);

/// <summary>
/// Copies or moves stored items between data workspaces (issue #15). A stored item is read, written and removed
/// through the store that owns it, so a transfer works the same whether the items are files in <c>data\</c> or rows in
/// <c>smoke.db</c>. Only the workspace in use is written into: Smoke reads its own data when it starts, so a transfer
/// ends with a restart.
/// </summary>
public static class WorkspaceTransfer
{
    /// <summary>
    /// The two items the user notices most are stored at the workspace root instead of with the other stored items, and
    /// each is more than one file. Their images are inside notes.json as data URLs, so they travel with it.
    /// </summary>
    private static readonly string[] RootSections = ["notes", "shortcuts"];

    /// <summary>
    /// The sync settings name one workspace's link to GitHub, and the gallery's settings name folders on this PC, so
    /// neither belongs in another workspace.
    /// </summary>
    private static bool Transferable(string key) => key != DataSync.ConfigKey && !DataSync.LocalOnly(key);

    private static string RootFor(string id) => DataWorkspaces.LocalRootFor(id);

    /// <summary>The files one root store is kept in, relative to the workspace folder.</summary>
    private static string[] FilesFor(string key) => key switch
    {
        "notes" => ["notes.json", "notes-deleted.json"],
        "shortcuts" => ["shortcuts.json", "shortcut-folders.json"],
        _ => [Path.Combine("data", key + ".json")],
    };

    private static bool IsRootSection(string key) => RootSections.Contains(key, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The stored items of a workspace with the size of each, read through its own store - or null when the workspace
    /// has no folder yet. It holds nothing, and opening a store is allowed to create one, which a listing must not do.
    /// </summary>
    private static Dictionary<string, long>? StoredSizes(string id)
    {
        var store = OpenFor(id);
        if (store is null) return null;
        try
        {
            var sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in store.Keys()) sizes[key] = store.Size(key);
            return sizes;
        }
        finally { store.Dispose(); }
    }

    /// <summary>The store that owns a workspace's stored items, or null when that workspace has no folder on this PC.</summary>
    private static IKvStore? OpenFor(string id)
    {
        var root = RootFor(id);
        return Directory.Exists(root) ? KvStores.Open(root) : null;
    }

    /// <summary>Every stored item either workspace has, with what Smoke calls it and where it exists today.</summary>
    public static List<TransferItem> Items(string fromId)
    {
        var from = Require(fromId);
        var to = DataWorkspaces.ActiveId;

        var source = StoredSizes(from) ?? new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var target = StoredSizes(to) ?? new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in RootSections) keys.Add(section);
        foreach (var key in source.Keys.Concat(target.Keys))
            if (Transferable(key) && IsFileName(key)) seen.Add(key);
        keys.AddRange(seen);
        keys.Sort(StringComparer.OrdinalIgnoreCase);

        return keys.Select(key =>
        {
            var (label, description) = DataSync.Describe(key);
            var (inSource, bytes) = SizeOf(RootFor(from), source, key);
            var (inTarget, _) = SizeOf(RootFor(to), target, key);
            return new TransferItem(key, label, description, inSource, inTarget, bytes);
        }).ToList();
    }

    /// <summary>Copies the chosen items into the workspace in use, replacing what is there. Moving also removes them from the other one.</summary>
    public static int Transfer(string fromId, IReadOnlyList<string> keys, bool move)
    {
        var from = Require(fromId);
        var to = DataWorkspaces.ActiveId;

        // One store for the other workspace, for as long as the transfer needs it.
        var source = OpenFor(from);
        try
        {
            var stored = (source?.Keys() ?? (IReadOnlyList<string>)[]).ToHashSet(StringComparer.OrdinalIgnoreCase);

            int done = 0;
            foreach (var key in keys.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Transferable(key)) continue;
                if (!IsRootSection(key) && !IsFileName(key)) continue;
                if (!ExistsIn(source, stored, from, key)) continue;

                // A stored item goes into the workspace in use through KvStore, which keeps its in-memory copy current.
                // Writing it straight to disk would let an open page, or a timer that saves, write its old copy back
                // over what was just brought in.
                if (IsRootSection(key)) CopyFiles(from, to, key, move);
                else PutFromSource(source!, key, move);
                done++;
            }

            if (done == 0) throw new InvalidOperationException("Nothing was copied: that workspace does not hold those items.");
            return done;
        }
        finally { source?.Dispose(); }
    }

    private static void PutFromSource(IKvStore source, string key, bool move)
    {
        try
        {
            // The text is copied as it is stored, so the value keeps the version tag the other workspace's pages hold.
            var text = source.StoredText(key) ?? throw new InvalidDataException($"'{key}' is not stored there.");
            using var doc = JsonDocument.Parse(text);
            KvStore.Put(key, doc.RootElement.Clone());
            if (move) source.Remove(key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
            or InvalidDataException or ArgumentException or KvUnavailableException)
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

    private static bool ExistsIn(IKvStore? source, HashSet<string> stored, string workspaceId, string key) =>
        IsRootSection(key)
            ? FilesFor(key).Any(f => File.Exists(Path.Combine(RootFor(workspaceId), f)))
            : source is not null && stored.Contains(key);

    // What one item costs in bytes, and whether this workspace has it.
    private static (bool Exists, long Bytes) SizeOf(string root, Dictionary<string, long> stored, string key)
    {
        if (!IsRootSection(key)) return stored.TryGetValue(key, out var bytes) ? (true, bytes) : (false, 0);

        long total = 0;
        bool exists = false;
        foreach (var file in FilesFor(key))
        {
            var path = Path.Combine(root, file);
            if (!File.Exists(path)) continue;
            exists = true;
            total += new FileInfo(path).Length;
        }
        return (exists, total);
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
