using AShort.Peers;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public sealed record PeerNameRequest(string? Name);
public sealed record SendMessageRequest(string? To, string? Text);

/// <summary>
/// Peers on the LAN and the messages between them, as used by the Messages page. These routes are not in the LAN
/// allowlist, so visitors on the network cannot reach them. Peers talk to each other through <see cref="PeerServer"/>.
/// </summary>
[ApiController]
public class PeersController : ControllerBase
{
    private readonly PeerIdentity _identity;
    private readonly PeerRegistry _registry;
    private readonly MessageStore _messages;
    private readonly ChatFeature _chat;
    private readonly PeerServer _server;
    private readonly PeerDiscovery _discovery;

    public PeersController(PeerIdentity identity, PeerRegistry registry, MessageStore messages, ChatFeature chat, PeerServer server, PeerDiscovery discovery)
    {
        _identity = identity;
        _registry = registry;
        _messages = messages;
        _chat = chat;
        _server = server;
        _discovery = discovery;
    }

    [HttpGet("/api/peers")]
    public IActionResult State() => Ok(new
    {
        self = new { id = _identity.Id, name = _identity.Name },
        listening = _server.IsRunning && _discovery.IsRunning,
        port = PeerServer.Port,
        error = _server.LastError ?? _discovery.LastError,
        peers = _registry.Live(),
    });

    [HttpPut("/api/peers/self")]
    public IActionResult Rename([FromBody] PeerNameRequest request)
    {
        _identity.Rename(request.Name);
        return State();
    }

    [HttpGet("/api/messages/threads")]
    public IActionResult Threads() => Ok(new { threads = _messages.Threads() });

    [HttpGet("/api/messages/{peerId}")]
    public IActionResult Thread(string peerId) => Ok(new { messages = _messages.Thread(peerId) });

    [HttpPost("/api/messages/{peerId}/read")]
    public IActionResult MarkRead(string peerId)
    {
        _messages.MarkRead(peerId);
        return NoContent();
    }

    [HttpPost("/api/messages")]
    public async Task<IActionResult> Send([FromBody] SendMessageRequest request)
    {
        if (string.IsNullOrEmpty(request.To)) return BadRequest(Error("Choose a peer to send to."));
        try
        {
            var message = await _chat.SendTextAsync(request.To, request.Text ?? string.Empty);
            return Ok(new { message });
        }
        catch (KeyNotFoundException ex) { return NotFound(Error(ex.Message)); }
        catch (ArgumentException ex) { return BadRequest(Error(ex.Message)); }
    }

    private static object Error(string message) => new { error = new { message } };
}
