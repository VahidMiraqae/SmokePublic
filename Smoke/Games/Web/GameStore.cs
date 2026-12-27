using System.IO;
using System.Text.Json;
using Smoke.Services;
using Smoke.Storage;

namespace Smoke.Games.Web;

/// <summary>Keeps unfinished games between runs. Problems with the disk are reported, but never stop a game.</summary>
/// <remarks>
/// The games are documents of Smoke's key/value store (one key per game, <c>smoke.games.&lt;name&gt;</c>), so they are
/// kept wherever the workspace keeps its settings rather than in a folder of their own. The store comes from the
/// constructor so a test can hand one a temporary folder instead of the store of the workspace in use.
/// </remarks>
public sealed class GameStore(StateSignal signal, IKvStore? store = null)
{
    private readonly IKvStore _store = store ?? Smoke.Data.KvStore.Shared;
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web);

    /// <summary>The owner tells our own games from those in a store copied from another computer.</summary>
    private sealed record Saved<T>(string Owner, T Content);

    private bool _failing;

    public void Save<T>(string name, T content)
    {
        try
        {
            _store.Put(Key(name), JsonSerializer.SerializeToElement(new Saved<T>(Environment.MachineName, content), Format));
            _failing = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            ErrorLog.Write("games store", e);
            if (!_failing) signal.Notice("Your games can't be saved right now. They will end if you close the app.");
            _failing = true;
        }
    }

    public T? Load<T>(string name) where T : class
    {
        try
        {
            var (value, _) = _store.Get(Key(name));
            var saved = value.Deserialize<Saved<T>>(Format);
            return saved?.Owner == Environment.MachineName ? saved.Content : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            ErrorLog.Write("games store", e);
        }
        return null;
    }

    private static string Key(string name) => "smoke.games." + name;
}
