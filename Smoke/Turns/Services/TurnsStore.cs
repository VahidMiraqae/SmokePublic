using System;
using System.IO;
using Smoke.Turns.Models;
using Newtonsoft.Json;

namespace Smoke.Turns.Services;

public interface ITurnsStore
{
    TurnsState Load();
    void Save(TurnsState state);
}

/// <summary>
/// Loads and saves the turns state as one stored document of the workspace (the key <c>smoke.turns</c>), like the notes
/// and the todos, so the workspace database, its nightly copy and its integrity check all cover it.
/// </summary>
/// <remarks>
/// It used to be <c>Turns\turns.log</c> beside the workspace's other files, where every save appended the whole state
/// and every load replayed the file to find its last readable line. The state is kept whole in either format, so
/// appending it bought nothing beyond a second copy of everything that had already been written; what it cost was a
/// reader that parsed all of it. Those old files are read once - the newest line of the log that still parses, or the
/// older whole-file <c>turns.json</c> when there is no log - and are left where they are as the rollback, exactly as
/// the other documents that moved in.
/// </remarks>
public class TurnsStore : ITurnsStore
{
    /// <summary>The stored key holding the whole state.</summary>
    public const string StateKey = "smoke.turns";

    private static string LegacyFolder => Path.Combine(Smoke.Data.DataWorkspaces.RoamingRoot, "Turns");

    private readonly object _lock = new object();
    private readonly Smoke.Storage.IKvStore _kv;
    private readonly string _legacyFolder;

    public TurnsStore() : this(Smoke.Data.KvStore.Shared, LegacyFolder) { }

    /// <summary>The store the state lives in, and the folder the old files sit in - separate so a test can use a temporary workspace.</summary>
    internal TurnsStore(Smoke.Storage.IKvStore store, string legacyFolder)
    {
        _kv = store;
        _legacyFolder = legacyFolder;
        ImportOnce(); // once per instance, never on every read: a later read would replace a newer value with the old file
    }

    public TurnsState Load()
    {
        lock (_lock)
        {
            var (value, _) = _kv.Get(StateKey);
            if (value.ValueKind != System.Text.Json.JsonValueKind.Object) return new TurnsState();
            return JsonConvert.DeserializeObject<TurnsState>(value.GetRawText()) ?? new TurnsState();
        }
    }

    /// <summary>Writes the whole state. A failed write is written to the error log and swallowed, as it was when this
    /// was a file: the manager keeps its in-memory copy for the rest of the session, and the turns timers that call
    /// this must not stop because one save did not land.</summary>
    public void Save(TurnsState state)
    {
        lock (_lock)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(JsonConvert.SerializeObject(state, Formatting.None));
                _kv.Put(StateKey, doc.RootElement.Clone());
            }
            catch (Exception ex) { Smoke.Services.ErrorLog.WriteOnce("turns save", ex); }
        }
    }

    /// <summary>
    /// Brings the state of a workspace that has not been opened since this changed into the store: the newest line of
    /// <c>turns.log</c> that still parses, or, when there is no log, the older whole-file <c>turns.json</c>. A key that
    /// already holds something keeps what it holds, and no file is changed.
    /// </summary>
    private void ImportOnce()
    {
        string? text = null;
        try
        {
            var log = Path.Combine(_legacyFolder, "turns.log");
            if (File.Exists(log))
            {
                foreach (var line in Smoke.Data.JsonLog.ReadLines(log, out _))
                {
                    // The newest line that still reads as a state is the state; a line cut short by a stopped process,
                    // or one that parses but holds nothing, is passed over rather than ending the read.
                    try { if (JsonConvert.DeserializeObject<TurnsState>(line) is not null) text = line; }
                    catch (JsonException) { }
                }
            }

            if (text is null)
            {
                var json = Path.Combine(_legacyFolder, "turns.json");
                if (File.Exists(json))
                {
                    var candidate = File.ReadAllText(json);
                    try { if (JsonConvert.DeserializeObject<TurnsState>(candidate) is not null) text = candidate; }
                    catch (JsonException) { }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // not readable right now; the next start imports it
        }

        if (text is null) return;
        try
        {
            _kv.Update(StateKey, current => current is null ? text : null); // null leaves an existing value alone
        }
        catch (Exception ex) { Smoke.Services.ErrorLog.Write("turns import", ex); }
    }
}
