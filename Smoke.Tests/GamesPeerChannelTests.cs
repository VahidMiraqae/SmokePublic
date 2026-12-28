using System.Net;
using System.Net.Sockets;
using Smoke.Games.Lan;
using Smoke.Peers;
using Xunit;

namespace Smoke.Tests;

/// <summary>Sends game messages between two real peer listeners on loopback, so the answers travel as they do on a network.</summary>
public sealed class GamesPeerChannelTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-game-tests", Guid.NewGuid().ToString("N"));
    private readonly List<PeerServer> _servers = [];
    private SmokePeerClient _asking = null!;
    private Uri _other = null!;
    private Guid _askingId;

    /// <summary>The other computer: it gives every request the status it is told to, with nothing else to say.</summary>
    private sealed class Answers(SmokePeerClient client, PeerRegistry registry, HttpStatusCode status) : IPeerFeature
    {
        public string Prefix => "games";
        public Task HandleAsync(PeerEnvelope e) => client.SendReplyAsync(registry.Find(e.From)!, e.Id, status);
    }

    /// <summary>This computer: it hands an answer to the request that waits for it.</summary>
    private sealed class Listens(SmokePeerClient client) : IPeerFeature
    {
        public string Prefix => "games";
        public Task HandleAsync(PeerEnvelope e)
        {
            var reply = System.Text.Json.JsonSerializer.Deserialize<GamesReply>(e.Payload, PeerProtocol.JsonOptions)!;
            client.Answer(reply.RequestId, (HttpStatusCode)reply.Status, reply.Body);
            return Task.CompletedTask;
        }
    }

    public Task InitializeAsync() => Task.CompletedTask;

    private async Task StartAsync(HttpStatusCode status)
    {
        var (idA, idB) = (new PeerIdentity(Path.Combine(_root, "a")), new PeerIdentity(Path.Combine(_root, "b")));
        var (portA, portB) = (FreePort(), FreePort());
        var registryB = new PeerRegistry();
        registryB.Seen(idA.Id, "Alice", "127.0.0.1", portA);
        _asking = new SmokePeerClient(idA);
        _askingId = Guid.Parse(idA.Id);
        _other = LanService.AddressOf(new PeerInfo(idB.Id, "Bob", "127.0.0.1", portB, DateTime.UtcNow));
        _servers.Add(new PeerServer(idA, [new Listens(_asking)], portA, "127.0.0.1"));
        _servers.Add(new PeerServer(idB, [new Answers(new SmokePeerClient(idB), registryB, status)], portB, "127.0.0.1"));
        foreach (var server in _servers) Assert.Null(await server.StartAsync());
    }

    private ChallengeRequest Challenge() =>
        new(Guid.NewGuid(), "token", new Announcement(Protocol.App, Protocol.Version, _askingId, "Alice", 0, "available"), "white", GameKind.Chess);

    [Fact]
    public async Task A_challenge_that_is_taken_is_answered_without_a_body()
    {
        await StartAsync(HttpStatusCode.OK);
        Assert.True((await _asking.ChallengeAsync(_other, Challenge())).Ok);
        Assert.True((await _asking.ReplyAsync(_other, new ChallengeReply(Guid.NewGuid(), "token", true))).Ok);
    }

    [Fact]
    public async Task A_refused_challenge_is_not_taken_for_a_computer_out_of_reach()
    {
        await StartAsync(HttpStatusCode.Conflict);
        Assert.Equal(HttpStatusCode.Conflict, (await _asking.ChallengeAsync(_other, Challenge())).StatusCode);
    }

    [Fact]
    public async Task A_sync_answered_without_a_body_keeps_its_status()
    {
        await StartAsync(HttpStatusCode.NotFound);
        var response = await _asking.SyncAsync(_other, new GameSync(Guid.NewGuid(), "token"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(response.Body);
    }

    public async Task DisposeAsync()
    {
        foreach (var server in _servers) await server.DisposeAsync();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
