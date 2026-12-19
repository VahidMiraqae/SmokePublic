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
    /// The sync settings name one workspace's link to GitHub, and the gallery's settings name folders on this PC, so
    /// neither belongs in another workspace. The notes and shortcuts documents and the keys behind them (their
    /// deletions, the folder names) do belong there: <see cref="DataSync.LocalOnly"/> hides those keys from the sync
    /// picker because the sync sends them inside the notes and shortcuts sections, but a transfer has to carry them.
    /// </summary>
    private static bool Transferable(string key) => key != DataSync.ConfigKey && !DataSync.MachineLocal(key);

    private static string RootFor(string id) => DataWorkspaces.LocalRootFor(id);

    /// <summary>
    /// The stored items of a workspace with the size of each, read through its own store - or null when the workspace
    /// has no folder yet. It holds nothing, and opening a store is allowed to create one, which a listing must not do.
    /// Some documents are still only a loose file in a workspace that has not been opened since they moved into the
    /// store, so the listing counts those too; the transfer itself brings them in.
    /// </summary>
    private static Dictionary<string, long>? StoredSizes(string id)
    {
        var store = OpenFor(id);
        if (store is null) return null;
        try
        {
            var sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in store.Keys()) sizes[key] = store.Size(key);
            foreach (var (key, bytes) in RootDocuments.Pending(RootFor(id)))
                if (!sizes.ContainsKey(key)) sizes[key] = bytes;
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
        foreach (var key in source.Keys.Concat(target.Keys))
            if (Transferable(key) && IsFileName(key)) seen.Add(key);
        keys.AddRange(seen);
        keys.Sort(StringComparer.OrdinalIgnoreCase);

        return keys.Select(key =>
        {
            var (label, description) = DataSync.Describe(key);
            var (inSource, bytes) = SizeOf(source, key);
            var (inTarget, _) = SizeOf(target, key);
            return new TransferItem(key, label, description, inSource, inTarget, bytes);
        }).ToList();
    }

    /// <summary>Copies the chosen items into the workspace in use, replacing what is there. Moving also removes them from the other one.</summary>
    public static int Transfer(string fromId, IReadOnlyList<string> keys, bool move)
    {
        var from = Require(fromId);

        // One store for the other workspace, for as long as the transfer needs it.
        var source = OpenFor(from);
        try
        {
            // The other workspace might never have been opened since these documents moved into the store, in which
            // case its notes are still only a file. Reading it means doing what its own stores would do on startup.
            if (source is not null) RootDocuments.ImportAll(source, RootFor(from));

            var stored = (source?.Keys() ?? (IReadOnlyList<string>)[]).ToHashSet(StringComparer.OrdinalIgnoreCase);

            int done = 0;
            foreach (var key in keys.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Transferable(key)) continue;
                if (!IsFileName(key)) continue;
                if (!ExistsIn(source, stored, key)) continue;

                // A stored item goes into the workspace in use through KvStore, which keeps its in-memory copy current.
                // Writing it straight to disk would let an open page, or a timer that saves, write its old copy back
                // over what was just brought in.
                if (CopyFromSource(source!, key, move)) done++;
            }

            if (done == 0) throw new InvalidOperationException("Nothing was copied: that workspace does not hold those items.");
            return done;
        }
        finally { source?.Dispose(); }
    }

    /// <summary>
    /// Copies one stored item from the other workspace into this one, and reports false when that particular item could
    /// not be read - one unreadable or broken document must not stop the others that were asked for.
    /// </summary>
    private static bool CopyFromSource(IKvStore source, string key, bool move)
    {
        string? text;
        try
        {
            // The text is copied as it is stored, so the value keeps the version tag the other workspace's pages hold.
            text = source.StoredText(key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or KvUnavailableException)
        {
            Smoke.Services.ErrorLog.Write($"transfer {key}", ex);
            return false;
        }
        if (text is null) return false;

        JsonElement value;
        try
        {
            using var doc = JsonDocument.Parse(text);
            value = doc.RootElement.Clone();
        }
        catch (JsonException ex) // stored text that does not parse stays where it is rather than being half-copied
        {
            Smoke.Services.ErrorLog.Write($"transfer {key}", ex);
            return false;
        }

        KvStore.Put(key, value); // a failure here is this workspace's own problem, and reaches the caller as before
        if (move) source.Remove(key);
        return true;
    }

    private static bool ExistsIn(IKvStore? source, HashSet<string> stored, string key) =>
        source is not null && stored.Contains(key);

    // What one item costs in bytes, and whether this workspace has it.
    private static (bool Exists, long Bytes) SizeOf(Dictionary<string, long> stored, string key) =>
        stored.TryGetValue(key, out var bytes) ? (true, bytes) : (false, 0);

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
