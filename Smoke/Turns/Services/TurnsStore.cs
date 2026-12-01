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
/// Loads/saves the turns state under %AppData%\AShort\Turns\turns.log. Each Save appends the whole state as one JSON line;
/// Load uses the last readable line. The log is compacted to one line when it is damaged or past the size threshold.
/// An existing turns.json (whole-file format) is migrated once and kept as turns.json.migrated.
/// </summary>
public class TurnsStore : ITurnsStore
{
    private static string Directory_ => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AShort", "Turns");

    private static string FilePath => Path.Combine(Directory_, "turns.log");

    private static string LegacyPath => Path.Combine(Directory_, "turns.json");

    private readonly object _lock = new object();
    private long _logBytes;

    public TurnsState Load()
    {
        lock (_lock)
        {
            if (!File.Exists(FilePath) && File.Exists(LegacyPath))
            {
                // One-time migration from the whole-file turns.json: write the log, then keep the old file as .migrated.
                var legacy = Smoke.Data.JsonFile.LoadOrDefault(LegacyPath, s => JsonConvert.DeserializeObject<TurnsState>(s), () => new TurnsState());
                try { Compact(legacy); } catch (IOException) { } // best effort: the legacy file is kept until the log is written
                if (File.Exists(LegacyPath) && File.Exists(FilePath)) File.Move(LegacyPath, LegacyPath + ".migrated", overwrite: true);
                return legacy;
            }

            var lines = Smoke.Data.JsonLog.ReadLines(FilePath, out var endsClean);
            TurnsState? state = null;
            var skipped = false;
            foreach (var line in lines)
            {
                try
                {
                    state = JsonConvert.DeserializeObject<TurnsState>(line) ?? state;
                }
                catch (JsonException)
                {
                    skipped = true;
                }
            }

            if (state is null)
            {
                // Nothing readable: set the damaged file aside so the next Save cannot overwrite it.
                if (lines.Count > 0) Smoke.Data.JsonFile.SetAside(FilePath);
                _logBytes = 0;
                return new TurnsState();
            }

            _logBytes = Smoke.Data.JsonLog.Size(FilePath);
            if (skipped || !endsClean || _logBytes > Smoke.Data.JsonLog.CompactThresholdBytes)
            {
                try { Compact(state); }
                catch { /* Best effort; the last readable state is already loaded. */ }
            }
            return state;
        }
    }

    public void Save(TurnsState state)
    {
        lock (_lock)
        {
            try
            {
                _logBytes = Smoke.Data.JsonLog.Append(FilePath, JsonConvert.SerializeObject(state, Formatting.None));
                if (_logBytes > Smoke.Data.JsonLog.CompactThresholdBytes) Compact(state);
            }
            catch
            {
                // Best effort; the manager keeps its in-memory copy authoritative for the session.
            }
        }
    }

    /// <summary>Rewrites the log with the given state as its only line.</summary>
    private void Compact(TurnsState state) =>
        _logBytes = Smoke.Data.JsonLog.Rewrite(FilePath, new[] { JsonConvert.SerializeObject(state, Formatting.None) });
}
