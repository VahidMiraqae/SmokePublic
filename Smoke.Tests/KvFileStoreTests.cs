using System.IO;
using System.Text.Json;
using Smoke.Data;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The contract the key/value store has to keep, whatever it is stored in: the stored text comes back byte for byte,
/// its tag is the hash of that text and changes only when the text changes, a write with a stale tag is refused, and
/// a file that cannot be parsed is set aside instead of overwritten. Smoke's sync and the browser's If-Match both
/// compare these tags, so the tests are written against the text and the tag, not against the file layout.
/// </summary>
public class KvFileStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "smoke-kv-tests-" + Guid.NewGuid().ToString("N"));
    private readonly KvFileStore _store;

    public KvFileStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _store = new KvFileStore(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private string FileFor(string key) => Path.Combine(_dir, key + ".json");

    [Fact]
    public void Put_then_Get_returns_the_same_text()
    {
        const string text = """{"items":[{"id":"a","text":"buy milk","due":"2026-01-01"}]}""";
        var tag = _store.Put("smoke.todos", Json(text));

        var (value, readTag) = _store.Get("smoke.todos");

        Assert.Equal(text, value.GetRawText());
        Assert.Equal(tag, readTag);
        Assert.Equal(KvKeys.Tag(text), tag);
    }

    [Fact]
    public void A_key_that_was_never_written_reads_as_null_with_the_empty_text_tag()
    {
        var (value, tag) = _store.Get("smoke.never");

        Assert.Equal(JsonValueKind.Null, value.ValueKind);
        Assert.Equal(KvKeys.Tag(null), tag);
    }

    [Fact]
    public void The_tag_changes_when_the_text_changes_and_not_when_the_same_text_is_written_again()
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
        _store.Put("smoke.snippets", Json("""[{"id":"a"},{"id":"b"}]""")); // another window saved first

        Assert.Throws<KvConflictException>(() =>
            _store.PutIfMatch("smoke.snippets", Json("""[{"id":"a"},{"id":"c"}]"""), stale));

        // The value that won is still the stored one.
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
    public void Update_receives_the_stored_text_and_null_leaves_the_file_alone()
    {
        var tag = _store.Put("smoke.lan", Json("""{"sections":["todos"]}"""));

        _store.Update("smoke.lan", current => current!.Replace("todos", "notes"));
        Assert.Equal("""{"sections":["notes"]}""", _store.Get("smoke.lan").Value.GetRawText());

        _store.Update("smoke.lan", _ => null);
        Assert.Equal("""{"sections":["notes"]}""", _store.Get("smoke.lan").Value.GetRawText());

        // A key with no file reaches the callback as null.
        string? seen = "not null";
        _store.Update("smoke.missing", current => { seen = current; return null; });
        Assert.Null(seen);
    }

    [Fact]
    public void All_lists_every_readable_key()
    {
        _store.Put("smoke.a", Json("""{"n":1}"""));
        _store.Put("smoke.b", Json("""{"n":2}"""));

        var all = _store.All();

        Assert.Equal(new[] { "smoke.a", "smoke.b" }, all.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        Assert.Equal("""{"n":2}""", all["smoke.b"].GetRawText());
    }

    [Fact]
    public void Remove_deletes_the_file_and_a_second_remove_does_nothing()
    {
        _store.Put("smoke.stopwatches", Json("[]"));
        _store.Remove("smoke.stopwatches");

        Assert.False(File.Exists(FileFor("smoke.stopwatches")));
        Assert.Equal(JsonValueKind.Null, _store.Get("smoke.stopwatches").Value.ValueKind);
        _store.Remove("smoke.stopwatches");
        Assert.DoesNotContain("smoke.stopwatches", _store.All().Keys);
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

        // Marker files beside the stored items are never keys.
        File.WriteAllText(Path.Combine(_dir, ".imported-to-sqlite"), DateTime.UtcNow.ToString("O"));

        Assert.Equal(new[] { "smoke.a", "smoke.b" }, _store.Keys().OrderBy(k => k, StringComparer.Ordinal).ToArray());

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
        _store.Put("smoke.sizes", Json("""{"n":"abc"}""")); // 11 ASCII bytes, exactly what was written

        Assert.Equal(11, _store.Size("smoke.sizes"));

        _store.Put("smoke.sizes", Json("""{"n":"abcd"}"""));
        Assert.Equal(12, _store.Size("smoke.sizes"));
    }

    [Fact]
    public void StoredText_reads_the_stored_text_without_parsing_it_or_setting_it_aside()
    {
        const string text = """{"b": 1, "a": [2, 3]}""";
        _store.Put("smoke.raw", Json(text));

        Assert.Equal(text, _store.StoredText("smoke.raw"));

        // Text that does not parse stays where it is: a copy or a rename must not lose it.
        var path = FileFor("smoke.broken");
        File.WriteAllText(path, "{ this is not json");
        Assert.Equal("{ this is not json", _store.StoredText("smoke.broken"));
        Assert.True(File.Exists(path));
        Assert.Empty(Directory.GetFiles(_dir, "smoke.broken.json.corrupt-*"));

        Assert.Null(_store.StoredText("smoke.never"));
        Assert.False(File.Exists(FileFor("smoke.never"))); // reading a missing key writes nothing
    }

    [Fact]
    public void A_second_store_over_the_same_folder_reads_what_the_first_wrote()
    {
        _store.Put("smoke.clocks.zones", Json("""["Europe/London"]"""));

        var reopened = new KvFileStore(_dir);

        Assert.Equal("""["Europe/London"]""", reopened.Get("smoke.clocks.zones").Value.GetRawText());
    }

    [Fact]
    public void Text_that_does_not_parse_reads_as_absent_and_is_left_out_of_All()
    {
        // Same contract as KvSqliteStoreTests.An_unparsable_value_reads_as_absent_yet_stays_stored: the bytes are
        // written by hand, because every write through the store parses the value first. ASCII, so Size is a byte
        // count that cannot be argued about.
        const string broken = "not json";
        var path = FileFor("smoke.http.saved");
        File.WriteAllText(path, broken);

        // Until something reads it the item is still there: listed, measured, and readable as raw text for a copy.
        Assert.Contains("smoke.http.saved", _store.Keys());
        Assert.Equal(broken.Length, _store.Size("smoke.http.saved"));
        Assert.Equal(broken, _store.StoredText("smoke.http.saved"));

        // Reading it says there is nothing at all - no value, and the tag of nothing - so a page sees an empty item
        // and sync never offers the section, never pushes "null" over the copy on GitHub.
        var (value, tag) = _store.Get("smoke.http.saved");

        Assert.Equal(JsonValueKind.Null, value.ValueKind);
        Assert.Equal(KvKeys.Tag(null), tag);
        Assert.DoesNotContain("smoke.http.saved", _store.All().Keys);

        // The bytes themselves are never replaced: they are set aside under another name, and a later Put of valid
        // JSON makes the key an ordinary, visible one again.
        Assert.Single(Directory.GetFiles(_dir, "smoke.http.saved.json.corrupt-*"));
        var put = _store.Put("smoke.http.saved", Json("""{"ok":true}"""));

        Assert.Equal("""{"ok":true}""", _store.Get("smoke.http.saved").Value.GetRawText());
        Assert.Equal(put, _store.Get("smoke.http.saved").Tag);
        Assert.Contains("smoke.http.saved", _store.All().Keys);
        Assert.Contains("smoke.http.saved", _store.Keys());
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_never_written_over() // the source of the server's 423
    {
        var path = FileFor("smoke.usage");
        File.WriteAllText(path, """{"five":{"used":40}}""");

        // Held without sharing, so the store cannot read it when it loads the folder.
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            _store.All(); // loads the folder and records the file as unreadable

            Assert.Throws<KvUnavailableException>(() => _store.Put("smoke.usage", Json("""{"five":{"used":60}}""")));
            Assert.Throws<KvUnavailableException>(() => _store.Remove("smoke.usage"));
        }

        // The bytes on disk are still the ones the store could not read.
        Assert.Equal("""{"five":{"used":40}}""", File.ReadAllText(path));
    }

    [Fact]
    public void Text_that_does_not_parse_is_set_aside_rather_than_replaced()
    {
        var path = FileFor("smoke.prayer");
        File.WriteAllText(path, "{ this is not json");

        var (value, tag) = _store.Get("smoke.prayer");

        Assert.Equal(JsonValueKind.Null, value.ValueKind);
        Assert.Equal(KvKeys.Tag(null), tag);
        Assert.False(File.Exists(path));
        Assert.Single(Directory.GetFiles(_dir, "smoke.prayer.json.corrupt-*"));
    }

    [Theory]
    [InlineData("smoke.http.saved")]
    [InlineData("smoke-topbar")]
    [InlineData("a.b_c-1")]
    public void A_key_that_needs_no_cleaning_is_the_file_name(string key)
    {
        _store.Put(key, Json("[]"));

        Assert.True(File.Exists(Path.Combine(_dir, key + ".json")));
        Assert.Equal("[]", _store.Get(key).Value.GetRawText());
    }

    [Fact]
    public void An_unsafe_character_in_a_key_becomes_an_underscore_and_an_empty_key_is_refused()
    {
        _store.Put("bad/key/../name", Json("[]"));

        Assert.Single(Directory.GetFiles(_dir, "*.json"));
        Assert.True(File.Exists(Path.Combine(_dir, "bad_key_.._name.json")));
        Assert.Throws<ArgumentException>(() => _store.Put("", Json("[]")));
        Assert.Throws<ArgumentException>(() => _store.Put(new string('x', 101), Json("[]")));
    }
}
