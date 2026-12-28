using System.Text.Json;
using Smoke.Peers;
using Xunit;

namespace Smoke.Tests;

/// <summary>The LAN chat history is a table of the workspace database, and the old log is replayed into it once.</summary>
public sealed class MessageStoreTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 1, 2, 12, 0, 0, DateTimeKind.Utc);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-messages-" + Guid.NewGuid().ToString("N"));
    private readonly string _peers;

    public MessageStoreTests()
    {
        _peers = Path.Combine(_root, "Peers");
        Directory.CreateDirectory(_peers);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private MessageStore Open() => new(_peers, _root);

    private static StoredMessage Message(string id, string peer = "p1", int minutes = 0, bool outgoing = false) => new()
    {
        Id = id, PeerId = peer, PeerName = "Peer " + peer, Text = "text " + id, Utc = Now.AddMinutes(minutes), Outgoing = outgoing,
        Status = outgoing ? MessageStatus.Sent : MessageStatus.Received,
    };

    [Fact]
    public void Every_field_of_a_message_survives_a_restart()
    {
        var message = Message("a", outgoing: true) with
        {
            Error = "no answer", Read = true, Seen = true, AttachmentName = "plan.pdf", AttachmentSize = 5_000_000_000, Edited = true,
        };
        using (var store = Open())
        {
            store.Add(message);
            store.Add(message with { Text = "a retried delivery" });
        }

        using var again = Open();
        Assert.Equal(message, Assert.Single(again.Thread("p1")));
        Assert.Equal(DateTimeKind.Utc, again.Find("a")!.Utc.Kind);
    }

    [Fact]
    public void Threads_show_the_last_message_and_the_unread_count_newest_first()
    {
        using var store = Open();
        store.Add(Message("a", "p1"));
        store.Add(Message("b", "p1", 1));
        store.Add(Message("c", "p2", 5));
        store.Add(Message("d", "p1", 2, outgoing: true));

        Assert.Equal([new("p2", "Peer p2", "text c", Now.AddMinutes(5), 1), new("p1", "Peer p1", "text d", Now.AddMinutes(2), 2)], store.Threads());
        Assert.True(store.MarkRead("p1"));
        Assert.False(store.MarkRead("p1"));
        Assert.Equal([1, 0], store.Threads().Select(t => t.Unread));
        Assert.True(store.MarkSeen("p1"));
        Assert.False(store.MarkSeen("p1"));
        Assert.True(store.Find("d")!.Seen);
        Assert.False(store.Find("a")!.Seen);
    }

    [Fact]
    public void Removing_a_message_takes_its_attachment_along()
    {
        using var store = Open();
        var id = Guid.NewGuid().ToString("N");
        store.Add(Message(id));
        store.SaveAttachment(id, [1, 2, 3]);
        Assert.NotNull(store.AttachmentPath(id));

        store.Remove(id);

        Assert.Null(store.Find(id));
        Assert.Null(store.AttachmentPath(id));
    }

    [Fact]
    public void The_old_log_is_replayed_once_with_its_receipts_and_deletions()
    {
        var log = Path.Combine(_peers, "messages.log");
        object[] records =
        [
            new { Message = Message("a") }, new { Message = Message("b", minutes: 1, outgoing: true) }, new { Message = Message("c", minutes: 2) },
            new { Read = "p1" }, new { Seen = "p1" }, new { Deleted = "c" },
            new { Message = Message("a") with { Text = "changed", Read = true } }, new { Message = Message("d", minutes: 3) },
        ];
        File.WriteAllLines(log, records.Select(r => JsonSerializer.Serialize(r)).Append("""{"Message":{"Id":"torn"""));

        using (var store = Open())
        {
            Assert.Equal(["changed", "text b", "text d"], store.Thread("p1").Select(m => m.Text));
            Assert.True(store.Find("b")!.Seen);
            Assert.Equal(1, store.Threads().Single().Unread);
            Assert.False(File.Exists(log));
            store.Remove("d");
        }

        // A log that could not be renamed at the time must not bring a deleted message back.
        File.Move(log + ".imported", log);
        using var again = Open();
        Assert.Null(again.Find("d"));
        Assert.True(File.Exists(log + ".imported"));
    }

    [Fact]
    public void Only_the_newest_messages_are_kept()
    {
        var log = Path.Combine(_peers, "messages.log");
        File.WriteAllLines(log, Enumerable.Range(0, MessageStore.MaxMessages + 5).Select(i => JsonSerializer.Serialize(new { Message = Message("m" + i) })));

        using var store = Open();
        store.Add(Message("last"));

        var thread = store.Thread("p1");
        Assert.Equal(MessageStore.MaxMessages, thread.Count);
        Assert.Equal("m6", thread[0].Id);
        Assert.Equal("last", thread[^1].Id);
    }
}
