using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using Smoke.Services;

namespace Smoke.Data;

/// <summary>
/// One-time move of data and settings from the old AShort name to Smoke. Every step is idempotent
/// and best effort: each one is wrapped on its own and nothing here throws.
/// </summary>
public static class LegacyNameMigration
{
    private const string OldName = "AShort";
    private const string NewName = "Smoke";
    private const string OldKeyPrefix = "ashort.";
    private const string NewKeyPrefix = "smoke.";
    private const string SyncKey = "sync";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string OldRunValue = "AShort";
    private const string OldApiKey = @"Software\AShort";
    private const string OldProtocolKey = @"Software\Classes\ashort";
    private const int Version = 1;

    /// <summary>Runs on every start. The folders and the registry belong to the PC, so they are done once, until the
    /// marker file for this version exists; the names inside a workspace are looked at every time one is opened.</summary>
    public static void Run()
    {
        if (!IsMigrated())
        {
            var ok = Step(MoveFolders);
            ok &= Step(CleanRegistry);
            if (ok) Step(WriteMarker);
        }

        RenameStoredNames();

        // Runs on every start, because installs that already have the marker still hold the removed token.
        Step(RemoveStaleKeys);
    }

    /// <summary>
    /// Renames the old names inside the workspace in use. It has no marker of its own: a workspace may be opened for the
    /// first time long after the PC was migrated, and with nothing left to rename this only lists the stored keys.
    /// </summary>
    internal static void RenameStoredNames()
    {
        Step(RenameStoredKeys);
        Step(RenameSyncSections);
    }

    // The MCP token was removed; its stored value is no longer used.
    private static void RemoveStaleKeys() => KvStore.Remove("smoke.mcp.tokens");

    private static string MarkerPath() =>
        Path.Combine(Smoke.Data.DataFolders.Local, NewName, "migration.json");

    private static bool IsMigrated() => File.Exists(MarkerPath());

    private static void WriteMarker()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath())!);
        File.WriteAllText(MarkerPath(), $"{{\"version\":{Version},\"completedUtc\":\"{DateTime.UtcNow:O}\"}}");
    }

    private static bool Step(Action action)
    {
        try { action(); return true; }
        catch (Exception ex) { Log(ex); return false; }
    }

    private static void Log(Exception ex)
    {
        try { ErrorLog.Write("LegacyNameMigration", ex); } catch { }
    }

    // a. Folders: <root>\AShort is merged into <root>\Smoke, then removed when empty.
    private static void MoveFolders()
    {
        MoveFolder(DataFolders.Local);
        MoveFolder(DataFolders.Roaming);
    }

    private static void MoveFolder(string root)
    {
        if (string.IsNullOrEmpty(root)) return;
        var source = Path.Combine(root, OldName);
        if (!Directory.Exists(source)) return;
        MergeDirectory(source, Path.Combine(root, NewName));
        if (Directory.Exists(source) && IsEmpty(source)) Directory.Delete(source);
        else if (Directory.Exists(source)) Log(new IOException($"Files were left in the old folder, not moved: {source}"));
    }

    private static void MergeDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);

        foreach (var file in Directory.GetFiles(source))
        {
            try
            {
                var destination = Path.Combine(target, Path.GetFileName(file));
                // Never overwrite: an existing target file stays, and the old copy stays with it.
                if (!File.Exists(destination)) File.Move(file, destination);
            }
            catch (Exception ex) { Log(ex); }
        }

        foreach (var dir in Directory.GetDirectories(source))
        {
            try
            {
                MergeDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
                if (IsEmpty(dir)) Directory.Delete(dir);
            }
            catch (Exception ex) { Log(ex); }
        }
    }

    private static bool IsEmpty(string dir) =>
        !Directory.EnumerateFileSystemEntries(dir).Any();

    // b. Stored items: ashort.* becomes smoke.* when the new name is not taken. The text is copied exactly as it is
    // kept - byte for byte, so its version tag (a hash of the text) does not change and sync does not see it as new -
    // and the old key is removed only after the copy succeeded.
    private static void RenameStoredKeys()
    {
        var store = KvStore.Shared;
        var keys = store.Keys();
        var taken = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        foreach (var key in keys)
        {
            if (!key.StartsWith(OldKeyPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            var target = NewKeyPrefix + key[OldKeyPrefix.Length..];
            try
            {
                if (taken.Contains(target)) continue; // never overwrite: what is already there stays
                var text = Smoke.Storage.KvStores.StoredText(store, key);
                if (text is null) continue;
                store.Update(target, _ => text); // written as it was read, even if it cannot be parsed
                taken.Add(target);
                store.Remove(key);
            }
            catch (Exception ex) { Log(ex); }
        }
    }

    // c. Sync config: renames "ashort.X" sections to "smoke.X" and drops the states of renamed sections, so they are pushed again as new files.
    private static void RenameSyncSections()
    {
        var (value, _) = KvStore.Get(SyncKey);
        if (value.ValueKind != JsonValueKind.Object) return;
        if (JsonNode.Parse(value.GetRawText()) is not JsonObject config) return;

        var renamed = new List<string>();
        if (config["Sections"] is JsonArray sections)
        {
            for (var i = 0; i < sections.Count; i++)
            {
                var section = sections[i]?.GetValue<string>();
                if (section is null || !section.StartsWith(OldKeyPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                renamed.Add(section);
                sections[i] = NewKeyPrefix + section[OldKeyPrefix.Length..];
            }
        }
        if (renamed.Count == 0) return;

        if (config["Sections"] is JsonArray current)
        {
            var distinct = current.Select(n => n?.GetValue<string>()).Where(s => s is not null).Distinct().ToList();
            current.Clear();
            foreach (var s in distinct) current.Add(s);
        }

        if (config["States"] is JsonObject states)
        {
            foreach (var key in renamed)
                states.Remove(key);
        }

        KvStore.Put(SyncKey, JsonSerializer.SerializeToElement(config));
    }

    // d. Registry: delete the old settings key and protocol registration, and move the start-with-Windows value.
    private static void CleanRegistry()
    {
        Step(() => Registry.CurrentUser.DeleteSubKeyTree(OldApiKey, throwOnMissingSubKey: false));
        Step(() => Registry.CurrentUser.DeleteSubKeyTree(OldProtocolKey, throwOnMissingSubKey: false));
        Step(MoveStartupValue);
    }

    private static void MoveStartupValue()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (run?.GetValue(OldRunValue) is not string command) return;
        run.SetValue(NewName, command);
        run.DeleteValue(OldRunValue, throwOnMissingValue: false);
    }
}
