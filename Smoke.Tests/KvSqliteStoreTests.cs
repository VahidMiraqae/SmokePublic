using System.IO;
using System.Text.Json;
using Smoke.Data;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The key/value contract again, this time against the SQLite engine: the same promises the file store is tested
/// against, because sync and the browser cannot tell the two apart. Kept as its own file so the file-layout tests in
/// <see cref="KvFileStoreTests"/> can stay about files.
/// </summary>
public class KvSqliteStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-kv-sqlite-" + Guid.NewGuid().ToString("N"));
    private readonly string _db;
    private readonly KvSqliteStore _store;

    public KvSqliteStoreTests()
    {
        Directory.CreateDirectory(_root);
        _db = KvSqliteStore.DatabaseFor(_root);
        _store = new KvSqliteStore(_db);
    }

    public void Dispose()
    {
        _store.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [Fact]
    public void The_data_file_is_one_file_per_workspace() =>
        Assert.Equal(Path.Combine(_root, "smoke.db"), _db);

    [Fact]
    public void Put_then_Get_returns_the_same_text_and_the_tag_of_that_text()
    {
        const string text = """{"items":[{"id":"a","text":"buy milk","due":"2026-01-01"}]}""";
        var tag = _store.Put("smoke.todos", Json(text));
        var (value, readTag) = _store.Get("smoke.todos");

        Assert.Equal(text, value.GetRawText());
        Assert.Equal(tag, readTag);
        Assert.Equal(KvKeys.Tag(text), tag);
    }

    [Fact]
    public void Text_is_stored_byte_for_byte_even_when_the_json_is_spaced_or_ordered_differently()
    {
        const string text = """{"b": 1, "a": [2, 3.0, true]}""";
        _store.Put("smoke.gear.params", Json(text));

        Assert.Equal(text, _store.Get("smoke.gear.params").Value.GetRawText());
    }

    [Fact]
    public void A_key_that_was_never_written_reads_as_null_with_the_empty_text_tag()
    {
        var (value, tag) = _store.Get("smoke.never");

        Assert.Equal(JsonValueKind.Null, value.ValueKind);
        Assert.Equal(KvKeys.Tag(null), tag);
    }

    [Fact]
    public void The_tag_changes_only_when_the_text_changes()
    {
        var first = _store.Put("smoke.timers", Json("""[{"id":"a","total":60}]"""));
        var same = _store.Put("smoke.timers", Json("""[{"id":"a","total":60}]"""));
        var other = _store.Put("smoke.timers", Json("""[{"id":"a","total":90}]"""));

        Assert.Equal(first, same);
        Assert.NotEqual(first, other);
    }

    [Fact]
    public void PutIfMatch_refuses_a_write_over_a_change_it_did_not_see()
    {
        var stale = _store.Put("smoke.snippets", Json("""[{"id":"a"}]"""));
        _store.Put("smoke.snippets", Json("""[{"id":"a"},{"id":"b"}]"""));

        Assert.Throws<KvConflictException>(() =>
            _store.PutIfMatch("smoke.snippets", Json("""[{"id":"a"},{"id":"c"}]"""), stale));
        Assert.Equal("""[{"id":"a"},{"id":"b"}]""", _store.Get("smoke.snippets").Value.GetRawText());
    }

    [Fact]
    public void PutIfMatch_writes_when_the_caller_holds_the_current_tag()
    {
        var tag = _store.Put("smoke.snippets", Json("""[{"id":"a"}]"""));
        var next = _store.PutIfMatch("smoke.snippets", Json("""[{"id":"a"},{"id":"b"}]"""), tag);

        Assert.Equal("""[{"id":"a"},{"id":"b"}]""", _store.Get("smoke.snippets").Value.GetRawText());
        Assert.Equal(KvKeys.Tag("""[{"id":"a"},{"id":"b"}]"""), next);
    }

    [Fact]
    public void Update_receives_the_stored_text_and_null_leaves_it_alone()
    {
        _store.Put("smoke.lan", Json("""{"sections":["todos"]}"""));

        _store.Update("smoke.lan", current => current!.Replace("todos", "notes"));
        Assert.Equal("""{"sections":["notes"]}""", _store.Get("smoke.lan").Value.GetRawText());

        _store.Update("smoke.lan", _ => null);
        Assert.Equal("""{"sections":["notes"]}""", _store.Get("smoke.lan").Value.GetRawText());

        string? seen = "not null";
        _store.Update("smoke.missing", current => { seen = current; return null; });
        Assert.Null(seen);
    }

    [Fact]
    public void All_lists_every_stored_key()
    {
        _store.Put("smoke.a", Json("""{"n":1}"""));
        _store.Put("smoke.b", Json("""{"n":22}"""));

        Assert.Equal(new[] { "smoke.a", "smoke.b" }, _store.All().Keys.ToArray());
    }

    [Fact]
    public void Remove_deletes_and_a_second_remove_does_nothing()
    {
        _store.Put("smoke.stopwatches", Json("[]"));
        _store.Remove("smoke.stopwatches");

        Assert.Equal(JsonValueKind.Null, _store.Get("smoke.stopwatches").Value.ValueKind);
        _store.Remove("smoke.stopwatches");
        Assert.Empty(_store.All());
    }

    [Fact]
    public void Keys_is_empty_for_a_store_with_nothing_in_it()
    {
        Assert.Empty(_store.Keys());
    }

    [Fact]
    public void Keys_lists_every_key_and_stops_listing_it_after_a_remove()
    {
        _store.Put("smoke.a", Json("""{"n":"abc"}"""));
        _store.Put("smoke.b", Json("""{"n":"abc"}"""));

        Assert.Equal(new[] { "smoke.a", "smoke.b" }, _store.Keys().ToArray());

        _store.Remove("smoke.a");
        Assert.Equal(new[] { "smoke.b" }, _store.Keys().ToArray());
    }

    [Fact]
    public void Size_of_a_key_that_was_never_written_is_zero()
    {
        Assert.Equal(0, _store.Size("smoke.never"));
    }

    [Fact]
    public void Size_counts_the_bytes_stored_for_a_key()
    {
        _store.Put("smoke.sizes", Json("""{"n":"abc"}""")); // 11 ASCII bytes, exactly what was stored

        Assert.Equal(11, _store.Size("smoke.sizes"));

        _store.Put("smoke.sizes", Json("""{"n":"abcd"}"""));
        Assert.Equal(12, _store.Size("smoke.sizes"));
    }

    [Fact]
    public void A_store_opened_again_over_the_same_file_reads_what_the_first_wrote()
    {
        _store.Put("smoke.clocks.zones", Json("""["Europe/London"]"""));
        _store.Dispose();

        using var reopened = new KvSqliteStore(_db);

        Assert.Equal("""["Europe/London"]""", reopened.Get("smoke.clocks.zones").Value.GetRawText());
    }

    [Fact]
    public void A_value_written_by_the_file_store_reads_here_unchanged()
    {
        var dir = Path.Combine(_root, "data");
        var files = new KvFileStore(dir);
        const string text = """{"five":{"time":"12:00","used":41}}""";
        files.Put("smoke.usage", Json(text));

        Assert.Equal(1, _store.ImportFiles(dir));

        Assert.Equal(text, _store.Get("smoke.usage").Value.GetRawText());
        Assert.Equal(KvKeys.Tag(text), _store.Get("smoke.usage").Tag);
    }

    [Fact]
    public void Import_leaves_the_files_behind_and_is_not_done_twice()
    {
        var dir = Path.Combine(_root, "data");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "smoke.nav.hidden.json"), """["/gear"]""");

        Assert.Equal(1, _store.ImportFiles(dir));
        Assert.Equal(0, _store.ImportFiles(dir)); // the folder is remembered as imported

        // The JSON files are the way back if the database is ever damaged, so importing never removes them.
        Assert.Equal("""["/gear"]""", File.ReadAllText(Path.Combine(dir, "smoke.nav.hidden.json")));
        Assert.Equal("""["/gear"]""", _store.Get("smoke.nav.hidden").Value.GetRawText());
    }

    [Fact]
    public void An_import_that_was_interrupted_is_tried_again_and_keeps_what_was_already_stored()
    {
        var dir = Path.Combine(_root, "data");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "smoke.a.json"), """[{"id":"first"}]""");
        Assert.Equal(1, _store.ImportFiles(dir));

        // The marker is written only after a whole pass; without it the next start offers the rest of the files.
        File.Delete(Path.Combine(dir, ".imported-to-sqlite"));
        File.WriteAllText(Path.Combine(dir, "smoke.b.json"), """[{"id":"second"}]""");

        Assert.Equal(1, _store.ImportFiles(dir)); // only the new key, smoke.a is already in the table
        Assert.Equal("""[{"id":"first"}]""", _store.Get("smoke.a").Value.GetRawText());
        Assert.Equal("""[{"id":"second"}]""", _store.Get("smoke.b").Value.GetRawText());
    }

    [Fact]
    public void Import_keeps_a_value_that_is_already_stored()
    {
        _store.Put("smoke.prayer.cards", Json("""[{"id":"newer"}]"""));

        var dir = Path.Combine(_root, "data");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "smoke.prayer.cards.json"), """[{"id":"older"}]""");

        _store.ImportFiles(dir);

        Assert.Equal("""[{"id":"newer"}]""", _store.Get("smoke.prayer.cards").Value.GetRawText());
    }

    [Fact]
    public void An_unparsable_value_reads_as_absent_yet_stays_stored()
    {
        // Same contract as KvFileStoreTests.Text_that_does_not_parse_reads_as_absent_and_is_left_out_of_All. The row
        // is written by hand with its own SQL, because every write through the store parses the value first. The text
        // is ASCII, so Size's byte count cannot be argued about.
        const string broken = "not json";
        StoredByHand("smoke.http.saved", broken);

        // It is a stored item: listed, measured, and readable as raw text for a copy or a rename.
        Assert.Contains("smoke.http.saved", _store.Keys());
        Assert.Equal(broken.Length, _store.Size("smoke.http.saved"));
        Assert.Equal(broken, _store.StoredText("smoke.http.saved"));

        // Reading it says there is nothing at all - no value, and the tag of nothing - so a page sees an empty item
        // and sync never offers the section, never pushes "null" over the copy on GitHub.
        var (value, tag) = _store.Get("smoke.http.saved");

        Assert.Equal(JsonValueKind.Null, value.ValueKind);
        Assert.Equal(KvKeys.Tag(null), tag);
        Assert.DoesNotContain("smoke.http.saved", _store.All().Keys);

        // A row is never set aside, rewritten or deleted by being read, so it is still listed and still measurable.
        Assert.Equal(broken, _store.StoredText("smoke.http.saved"));
        Assert.Contains("smoke.http.saved", _store.Keys());
        Assert.Equal(broken.Length, _store.Size("smoke.http.saved"));

        // A later Put of valid JSON replaces the text in place and makes the key visible again.
        var put = _store.Put("smoke.http.saved", Json("""{"ok":true}"""));

        Assert.Equal("""{"ok":true}""", _store.Get("smoke.http.saved").Value.GetRawText());
        Assert.Equal(put, _store.Get("smoke.http.saved").Tag);
        Assert.Contains("smoke.http.saved", _store.All().Keys);
        Assert.Contains("smoke.http.saved", _store.Keys());
    }

    /// <summary>Puts text in the table straight from SQL, as a hand-edited database or a broken build would have.</summary>
    private void StoredByHand(string key, string text)
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_db}");
        connection.Open();
        var insert = connection.CreateCommand();
        insert.CommandText = "INSERT INTO kv (key, value, updated_at) VALUES ($key, $value, $at)";
        insert.Parameters.AddWithValue("$key", key);
        insert.Parameters.AddWithValue("$value", text);
        insert.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("O"));
        insert.ExecuteNonQuery();
    }

    [Fact]
    public void An_unsafe_key_is_stored_in_its_safe_form_and_an_empty_or_overlong_key_is_refused()
    {
        _store.Put("bad/key/../name", Json("[]"));

        Assert.Equal(new[] { "bad_key_.._name" }, _store.All().Keys.ToArray());
        Assert.Throws<ArgumentException>(() => _store.Put("", Json("[]")));
        Assert.Throws<ArgumentException>(() => _store.Put(new string('x', 101), Json("[]")));
    }

    [Fact]
    public void The_journal_is_wal_so_a_second_reader_does_not_block_the_writer()
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_db}");
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode";
        Assert.Equal("wal", Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture));
    }
}
