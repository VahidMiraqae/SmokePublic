using Smoke.Data;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>The clipboard history is kept in the workspace database, encrypted, and the old log is read once and then gone.</summary>
public sealed class ClipboardTableTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 1, 2, 12, 0, 0, DateTimeKind.Utc);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-clip-" + Guid.NewGuid().ToString("N"));

    public ClipboardTableTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static ClipEntry Entry(string id, string text, int minutes = 0, bool pinned = false) =>
        new() { Id = id, Text = text, TimeUtc = Now.AddMinutes(minutes), Pinned = pinned };

    private void WriteLog(params ClipboardRules.Record[] records) =>
        File.WriteAllLines(Path.Combine(_root, "clipboard.log"), records.Select(ClipboardRules.Encode));

    [Fact]
    public void Entries_come_back_newest_first_with_their_pin_and_the_pause()
    {
        using (var table = new ClipboardTable(_root))
        {
            table.Save(Entry("a", "first"));
            table.Save(Entry("b", "second", 1, pinned: true));
            table.Save(Entry("c", "third", 2));
            table.Save(Entry("a", "first", 3), removed: ["c"]);
            table.SetPaused(true);
        }

        using var again = new ClipboardTable(_root);
        var state = again.Load();
        Assert.Equal(["first", "second"], state.Items.Select(i => i.Text));
        Assert.True(state.Items[1].Pinned);
        Assert.Equal(Now.AddMinutes(3), state.Items[0].TimeUtc);
        Assert.True(state.Paused);
    }

    [Fact]
    public void The_copied_text_is_not_readable_in_the_database_file()
    {
        using (var table = new ClipboardTable(_root)) table.Save(Entry("a", "a-very-visible-text"));

        var bytes = Directory.GetFiles(_root, "smoke.db*").SelectMany(File.ReadAllBytes).ToArray();
        Assert.DoesNotContain("a-very-visible-text", System.Text.Encoding.UTF8.GetString(bytes));
        Assert.DoesNotContain("a-very-visible-text", System.Text.Encoding.Unicode.GetString(bytes));
    }

    [Fact]
    public void Only_old_unpinned_rows_expire()
    {
        using var table = new ClipboardTable(_root);
        table.Save(Entry("old", "old", -60));
        table.Save(Entry("kept", "kept", -60, pinned: true));
        table.Save(Entry("new", "new"));

        table.RemoveOlderThan(Now.AddMinutes(-1));

        Assert.Equal(["new", "kept"], table.Load().Items.Select(i => i.Id));
    }

    [Fact]
    public void The_old_log_is_replayed_once_and_then_deleted()
    {
        WriteLog(
            new() { Op = "state", Items = [Entry("a", "one")] },
            new() { Op = "top", Entry = Entry("b", "two", 1) },
            new() { Op = "top", Entry = Entry("c", "three", 2) },
            new() { Op = "pin", Id = "a", Flag = true },
            new() { Op = "del", Id = "c" },
            new() { Op = "pause", Flag = true });
        File.AppendAllText(Path.Combine(_root, "clipboard.log"), "torn-line");

        using (var table = new ClipboardTable(_root))
        {
            var state = table.Load();
            Assert.Equal(["two", "one"], state.Items.Select(i => i.Text));
            Assert.True(state.Items[1].Pinned);
            Assert.True(state.Paused);
            Assert.False(File.Exists(Path.Combine(_root, "clipboard.log")));
            table.Remove(["b"]);
        }

        // A log that could not be deleted at the time must not bring a removed entry back.
        WriteLog(new ClipboardRules.Record { Op = "top", Entry = Entry("b", "two", 1) });
        using var again = new ClipboardTable(_root);
        Assert.Equal(["one"], again.Load().Items.Select(i => i.Text));
        Assert.False(File.Exists(Path.Combine(_root, "clipboard.log")));
    }

    [Fact]
    public void A_database_that_cannot_be_opened_keeps_the_old_log()
    {
        WriteLog(new ClipboardRules.Record { Op = "top", Entry = Entry("a", "one") });
        File.WriteAllText(Path.Combine(_root, "smoke.db"), "this is not a database, and long enough to be read as a broken one");

        using var table = new ClipboardTable(_root);

        Assert.Equal("one", Assert.Single(table.Load().Items).Text);
        Assert.True(File.Exists(Path.Combine(_root, "clipboard.log")));
        Assert.False(RootDocuments.Handled(_root, "clipboard.log"));
    }
}
