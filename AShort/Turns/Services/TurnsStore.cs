using System;
using System.IO;
using AShort.Turns.Models;
using Newtonsoft.Json;

namespace AShort.Turns.Services;

public interface ITurnsStore
{
    TurnsState Load();
    void Save(TurnsState state);
}

/// <summary>
/// Loads/saves the whole turns state under %AppData%\AShort\Turns\turns.json
/// (same pattern as the other feature stores).
/// </summary>
public class TurnsStore : ITurnsStore
{
    private static string Directory_ => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AShort", "Turns");

    private static string FilePath => Path.Combine(Directory_, "turns.json");

    private readonly object _lock = new object();

    public TurnsState Load()
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonConvert.DeserializeObject<TurnsState>(File.ReadAllText(FilePath)) ?? new TurnsState();
            }
            catch
            {
            }

            return new TurnsState();
        }
    }

    public void Save(TurnsState state)
    {
        lock (_lock)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Directory_);
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(state, Formatting.Indented));
            }
            catch
            {
                // Best effort; the manager keeps its in-memory copy authoritative for the session.
            }
        }
    }
}
