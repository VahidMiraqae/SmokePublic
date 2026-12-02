using Smoke.Peers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace Smoke.Web.Controllers;

public sealed record PeerNameRequest(string? Name);
public sealed record SendMessageRequest(string? To, string? Text);
public sealed record SendFileRequest(string? To, string? Text, string? Name, string? Data);
public sealed record EditMessageRequest(string? Text);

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
        typing = _chat.TypingPeerIds(),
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
    public async Task<IActionResult> MarkRead(string peerId)
    {
        await _chat.MarkReadAsync(peerId);
        return NoContent();
    }

    [HttpPost("/api/messages/{peerId}/typing")]
    public async Task<IActionResult> Typing(string peerId)
    {
        try
        {
            await _chat.SendTypingAsync(peerId);
            return NoContent();
        }
        catch (KeyNotFoundException ex) { return NotFound(Error(ex.Message)); }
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

    [HttpPost("/api/messages/file")]
    public async Task<IActionResult> SendFile([FromBody] SendFileRequest request)
    {
        if (string.IsNullOrEmpty(request.To)) return BadRequest(Error("Choose a peer to send to."));
        byte[] data;
        try { data = Convert.FromBase64String(request.Data ?? string.Empty); }
        catch (FormatException) { return BadRequest(Error("The attachment could not be read.")); }
        try
        {
            var message = await _chat.SendFileAsync(request.To, request.Text, request.Name ?? string.Empty, data);
            return Ok(new { message });
        }
        catch (KeyNotFoundException ex) { return NotFound(Error(ex.Message)); }
        catch (ArgumentException ex) { return BadRequest(Error(ex.Message)); }
    }

    [HttpPut("/api/messages/item/{messageId}")]
    public async Task<IActionResult> Edit(string messageId, [FromBody] EditMessageRequest request)
    {
        try
        {
            var (message, peerError) = await _chat.EditAsync(messageId, request.Text);
            return Ok(new { message, peerError });
        }
        catch (KeyNotFoundException ex) { return NotFound(Error(ex.Message)); }
        catch (ArgumentException ex) { return BadRequest(Error(ex.Message)); }
    }

    [HttpDelete("/api/messages/item/{messageId}")]
    public async Task<IActionResult> Delete(string messageId)
    {
        try
        {
            var peerError = await _chat.DeleteAsync(messageId);
            return Ok(new { peerError });
        }
        catch (KeyNotFoundException ex) { return NotFound(Error(ex.Message)); }
        catch (ArgumentException ex) { return BadRequest(Error(ex.Message)); }
    }

    [HttpGet("/api/messages/files/{messageId}")]
    public IActionResult File(string messageId)
    {
        var message = _messages.Find(messageId);
        var path = _messages.AttachmentPath(messageId);
        if (message?.AttachmentName is null || path is null) return NotFound();
        new FileExtensionContentTypeProvider().TryGetContentType(message.AttachmentName, out var contentType);
        return PhysicalFile(path, contentType ?? "application/octet-stream", message.AttachmentName);
    }

    private static object Error(string message) => new { error = new { message } };
}
