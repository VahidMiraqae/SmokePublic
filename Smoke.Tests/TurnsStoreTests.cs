using System.IO;
using Smoke.Storage;
using Smoke.Turns.Models;
using Smoke.Turns.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The turns state is one stored document of the workspace now (<c>smoke.turns</c>) instead of a log that every save
/// appended the whole state to. These tests build a temporary workspace: a key/value store, and for the import tests an
/// old <c>Turns</c> folder beside it.
/// </summary>
public sealed class TurnsStoreTests : IDisposable
{
    private readonly List<string> _roots = new();

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var root in _roots)
            try { Directory.Delete(root, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // left behind, the test still passed
    }

    private static (IKvStore store, string legacyFolder) NewWorkspace(bool sqlite)
    {
        var root = Path.Combine(Path.GetTempPath(), "smoke-turns-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var legacy = Path.Combine(root, "Turns");
        Directory.CreateDirectory(legacy);
        var store = sqlite
            ? new KvSqliteStore(KvSqliteStore.DatabaseFor(root))
            : (IKvStore)new KvFileStore(Path.Combine(root, "data"));
        return (store, legacy);
    }

    private static TurnsState State(string name) => new()
    {
        People = { new Person { Id = "p1", Name = name } },
        Rotations = { new Rotation { Id = "r1", Name = "Kitchen", People = { name } } },
    };

    [Theory][InlineData(true)][InlineData(false)]
    public void The_state_written_once_is_read_back_by_a_new_instance(bool sqlite)
    {
        var (store, legacy) = NewWorkspace(sqlite);
        using var unused = store;

        new TurnsStore(store, legacy).Save(State("Vahid"));

        // A new instance - what the next start of Smoke is - reads the same state back.
        var again = new TurnsStore(store, legacy).Load();
        Assert.Equal("Vahid", Assert.Single(again.People).Name);
        Assert.Equal("Kitchen", Assert.Single(again.Rotations).Name);
    }

    [Theory][InlineData(true)][InlineData(false)]
    public void Nothing_stored_and_no_old_files_gives_an_empty_state(bool sqlite)
    {
        var (store, legacy) = NewWorkspace(sqlite);
        using var unused = store;

        var state = new TurnsStore(store, legacy).Load();
        Assert.Empty(state.People);
        Assert.Empty(state.Rotations);
    }

    /// <summary>The old format appended the whole state on every save, so the newest line that still parses is the
    /// state: a line cut short when Smoke stopped is passed over rather than ending the read.</summary>
    [Theory][InlineData(true)][InlineData(false)]
    public void The_last_readable_line_of_the_old_log_is_the_state(bool sqlite)
    {
        var (store, legacy) = NewWorkspace(sqlite);
        using var unused = store;

        File.WriteAllText(Path.Combine(legacy, "turns.log"),
          """{"People":[{"Id":"p1","Name":"oldest"}],"Rotations":[]}""" + "\n" +
          """{"People":[{"Id":"p2","Name":"newest"}],"Rotations":[]}""" + "\n" +
          """{"People":[{"Id":"p3","Name":"cut short""");

        var state = new TurnsStore(store, legacy).Load();
        Assert.Equal("newest", Assert.Single(state.People).Name);

        // And it is imported once: the store is what the next instance reads, even when the file says something else.
        File.WriteAllText(Path.Combine(legacy, "turns.log"),
          """{"People":[{"Id":"p9","Name":"newer in the file"}],"Rotations":[]}""" + "\n");
        Assert.Equal("newest", Assert.Single(new TurnsStore(store, legacy).Load().People).Name);
    }

    [Theory][InlineData(true)][InlineData(false)]
    public void The_older_whole_file_state_is_imported_when_there_is_no_log(bool sqlite)
    {
        var (store, legacy) = NewWorkspace(sqlite);
        using var unused = store;

        File.WriteAllText(Path.Combine(legacy, "turns.json"),
          """{"People":[{"Id":"p1","Name":"from the file"}],"Rotations":[]}""");

        Assert.Equal("from the file", Assert.Single(new TurnsStore(store, legacy).Load().People).Name);
        Assert.True(File.Exists(Path.Combine(legacy, "turns.json"))); // left behind as the rollback
    }

    [Theory][InlineData(true)][InlineData(false)]
    public void An_old_file_that_does_not_parse_gives_an_empty_state_and_leaves_the_key_writable(bool sqlite)
    {
        var (store, legacy) = NewWorkspace(sqlite);
        using var unused = store;

        File.WriteAllText(Path.Combine(legacy, "turns.log"), "{ this is not json ]\n");

        var turns = new TurnsStore(store, legacy);
        Assert.Empty(turns.Load().People);

        turns.Save(State("written after"));
        Assert.Equal("written after", Assert.Single(new TurnsStore(store, legacy).Load().People).Name);
    }

    /// <summary>A line of the old log that parses but holds no state (a save that stopped mid-write can leave one) is
    /// passed over, so it cannot become the imported state in place of the real line before it.</summary>
    [Theory][InlineData(true)][InlineData(false)]
    public void A_line_of_the_old_log_that_holds_no_state_is_passed_over(bool sqlite)
    {
        var (store, legacy) = NewWorkspace(sqlite);
        using var unused = store;

        File.WriteAllText(Path.Combine(legacy, "turns.log"),
          """{"People":[{"Id":"p1","Name":"kept"}],"Rotations":[]}""" + "\nnull\n");

        Assert.Equal("kept", Assert.Single(new TurnsStore(store, legacy).Load().People).Name);
    }

    /// <summary>A stored value that is not an object (a damaged row, or a document written by something else) reads as
    /// no state rather than throwing.</summary>
    [Theory][InlineData(true)][InlineData(false)]
    public void A_stored_value_that_is_not_an_object_reads_as_no_state(bool sqlite)
    {
        var (store, legacy) = NewWorkspace(sqlite);
        using var unused = store;

        store.Put("smoke.turns", System.Text.Json.JsonDocument.Parse("[]").RootElement.Clone());
        Assert.Empty(new TurnsStore(store, legacy).Load().People);
    }
}
