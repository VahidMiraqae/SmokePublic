using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Smoke.Peers;
using Xunit;

namespace Smoke.Tests;

/// <summary>Runs two real peer listeners on loopback and checks that messages travel between them.</summary>
public sealed class PeerMessagingTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-peer-tests", Guid.NewGuid().ToString("N"));
    private PeerIdentity _idA = null!;
    private PeerIdentity _idB = null!;
    private MessageStore _storeA = null!;
    private MessageStore _storeB = null!;
    private ChatFeature _chatA = null!;
    private ChatFeature _chatB = null!;
    private PeerRegistry _registryA = null!;
    private PeerServer _serverA = null!;
    private PeerServer _serverB = null!;
    private int _portB;

    public async Task InitializeAsync()
    {
        _idA = new PeerIdentity(Path.Combine(_root, "a"));
        _idA.Rename("Alice");
        _idB = new PeerIdentity(Path.Combine(_root, "b"));
        _idB.Rename("Bob");
        _storeA = new MessageStore(Path.Combine(_root, "a"));
        _storeB = new MessageStore(Path.Combine(_root, "b"));

        _registryA = new PeerRegistry();
        _chatA = new ChatFeature(_storeA, _idA, _registryA);
        var registryB = new PeerRegistry();
        _chatB = new ChatFeature(_storeB, _idB, registryB);

        var portA = FreePort();
        _portB = FreePort();
        _serverA = new PeerServer(_idA, new[] { _chatA }, portA, "127.0.0.1");
        _serverB = new PeerServer(_idB, new[] { _chatB }, _portB, "127.0.0.1");
        Assert.Null(await _serverA.StartAsync());
        Assert.Null(await _serverB.StartAsync());

        _registryA.Seen(_idB.Id, "Bob", "127.0.0.1", _portB);
        registryB.Seen(_idA.Id, "Alice", "127.0.0.1", portA);
    }

    public async Task DisposeAsync()
    {
        await _serverA.DisposeAsync();
        await _serverB.DisposeAsync();
        _storeA.Dispose();
        _storeB.Dispose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    [Fact]
    public async Task A_text_message_reaches_the_other_peer_and_is_stored_on_both_sides()
    {
        var sent = await _chatA.SendTextAsync(_idB.Id, "  hello Bob  ");

        Assert.Equal(MessageStatus.Sent, sent.Status);
        Assert.Equal("hello Bob", sent.Text);
        Assert.True(sent.Outgoing);
        Assert.Equal("Bob", _storeA.Thread(_idB.Id).Single().PeerName);

        var received = Assert.Single(_storeB.Thread(_idA.Id));
        Assert.Equal("hello Bob", received.Text);
        Assert.Equal("Alice", received.PeerName);
        Assert.False(received.Outgoing);
        Assert.Equal(1, _storeB.Threads().Single().Unread);

        _storeB.MarkRead(_idA.Id);
        Assert.Equal(0, _storeB.Threads().Single().Unread);
    }

    [Fact]
    public async Task Reading_a_message_tells_the_sender_it_was_seen_and_typing_reaches_the_receiver()
    {
        var sent = await _chatA.SendTextAsync(_idB.Id, "hi");
        Assert.False(_storeA.Find(sent.Id)?.Seen);

        await _chatB.MarkReadAsync(_idA.Id);
        Assert.True(_storeA.Find(sent.Id)?.Seen);

        Assert.True(await _chatA.SendTypingAsync(_idB.Id));
        Assert.Contains(_idA.Id, _chatB.TypingPeerIds());
    }

    [Fact]
    public async Task Editing_and_deleting_an_own_message_reach_the_receiver()
    {
        var sent = await _chatA.SendTextAsync(_idB.Id, "first");

        var (edited, peerError) = await _chatA.EditAsync(sent.Id, "second");
        Assert.Null(peerError);
        Assert.True(edited.Edited);
        Assert.Equal("second", _storeB.Find(sent.Id)?.Text);
        Assert.True(_storeB.Find(sent.Id)?.Edited);

        Assert.Null(await _chatA.DeleteAsync(sent.Id));
        Assert.Null(_storeA.Find(sent.Id));
        Assert.Null(_storeB.Find(sent.Id));
    }

    [Fact]
    public async Task Sending_to_a_peer_that_is_not_online_is_refused()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _chatA.SendTextAsync("nobody", "hi"));
    }

    [Fact]
    public async Task Sending_an_empty_message_is_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _chatA.SendTextAsync(_idB.Id, "   "));
    }

    [Fact]
    public async Task The_listener_refuses_its_own_envelopes_and_kinds_it_does_not_handle()
    {
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_portB}") };
        var text = JsonSerializer.SerializeToElement(new { text = "x" });

        var own = new PeerEnvelope(Guid.NewGuid().ToString("N"), ChatFeature.TextKind, _idB.Id, "Bob", DateTime.UtcNow, text);
        var ownResponse = await http.PostAsJsonAsync("/peer/envelope", own, PeerProtocol.JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, ownResponse.StatusCode);

        var unknown = new PeerEnvelope(Guid.NewGuid().ToString("N"), "chess.move", _idA.Id, "Alice", DateTime.UtcNow, text);
        var unknownResponse = await http.PostAsJsonAsync("/peer/envelope", unknown, PeerProtocol.JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, unknownResponse.StatusCode);

        Assert.Empty(_storeB.Thread(_idA.Id));
    }

    [Fact]
    public void A_peer_drops_off_when_it_stops_announcing()
    {
        var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var registry = new PeerRegistry(() => now);
        registry.Seen("p1", "Pat", "10.0.0.5", 5255);
        Assert.Single(registry.Live());

        now = now.AddSeconds(16);
        Assert.Empty(registry.Live());
        Assert.Null(registry.Find("p1"));
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
