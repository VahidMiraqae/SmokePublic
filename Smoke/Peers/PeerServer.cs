using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Smoke.Peers;

/// <summary>
/// Peer listener on TCP port 5255, bound to every network interface. It is separate from the Smoke API (loopback only)
/// and from the share listener, so LAN peers can deliver envelopes without any other route becoming reachable.
/// Only GET /peer/hello and POST /peer/envelope are mapped.
/// </summary>
public sealed class PeerServer : IAsyncDisposable
{
    public const int Port = 5255;
    // Large enough for one attachment (base64 in the JSON envelope). Text is capped far lower in ChatFeature.
    public const int MaxEnvelopeBytes = 16 * 1024 * 1024;
    private const int MaxIdLength = 64;
    private const int MaxKindLength = 64;

    private readonly PeerIdentity _identity;
    private readonly Dictionary<string, IPeerFeature> _features;
    private readonly PeerRegistry? _registry;
    private readonly int _port;
    private readonly string _bind;
    private WebApplication? _app;

    /// <param name="features">Features that receive envelopes, matched by their prefix.</param>
    /// <param name="bind">Address to listen on. The default is every interface, which is what peers need.</param>
    /// <param name="registry">Where a sender is put on the peer list, so a feature can answer a peer it has not heard from.</param>
    public PeerServer(PeerIdentity identity, IEnumerable<IPeerFeature> features, int port = Port, string bind = "0.0.0.0", PeerRegistry? registry = null)
    {
        _identity = identity;
        _features = features.ToDictionary(f => f.Prefix, StringComparer.OrdinalIgnoreCase);
        _registry = registry;
        _port = port;
        _bind = bind;
    }

    public bool IsRunning => _app is not null;
    public string? LastError { get; private set; }

    /// <summary>Starts listening. Returns null on success, or a readable reason.</summary>
    public async Task<string?> StartAsync()
    {
        if (_app is not null) return null;
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = AppContext.BaseDirectory,
            });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls($"http://{_bind}:{_port}");
            builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = MaxEnvelopeBytes);

            var app = builder.Build();
            app.MapGet("/peer/hello", () => Results.Json(new { id = _identity.Id, name = _identity.Name }));
            // Cast to Delegate so the IResult is written to the response; a Task<IResult> method would otherwise run as a RequestDelegate and drop it.
            app.MapPost("/peer/envelope", (Delegate)ReceiveAsync);

            await app.StartAsync();
            _app = app;
            LastError = null;
            return null;
        }
        catch (Exception ex)
        {
            _app = null;
            LastError = $"Could not listen for peers on port {_port}: {ex.Message}";
            return LastError;
        }
    }

    public async Task StopAsync()
    {
        if (_app is null) return;
        var app = _app;
        _app = null;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await app.StopAsync(cts.Token);
        }
        catch { }
        try { await app.DisposeAsync(); } catch { }
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private async Task<IResult> ReceiveAsync(HttpContext context)
    {
        PeerEnvelope? envelope;
        try
        {
            envelope = await context.Request.ReadFromJsonAsync<PeerEnvelope>(PeerProtocol.JsonOptions, context.RequestAborted);
        }
        catch (JsonException)
        {
            return Error(400, "ERR_PEER_BAD_JSON", "The message is not valid JSON.");
        }
        catch (BadHttpRequestException ex)
        {
            return Error(ex.StatusCode, "ERR_PEER_REQUEST", "The message could not be read.");
        }

        if (envelope is null || !IsWellFormed(envelope))
            return Error(400, "ERR_PEER_INVALID", "The message is missing required fields.");
        if (envelope.From == _identity.Id)
            return Error(400, "ERR_PEER_SELF", "This peer does not accept its own messages.");

        // A peer that talks to us is on the list, whether or not discovery heard it. On a LAN that blocks the
        // broadcast, the far side has no entry from UDP, so without this a feature could not answer a challenge
        // or sync - it only knows the peers discovery found. The entry is kept for <see cref="PeerRegistry.Timeout"/>.
        // Seen replaces the whole entry, so this never rewrites a peer discovery already found somewhere else: it
        // writes when the id is not on the list yet, and afterwards only while the peer is still on the list at this
        // same address, which is what keeps a peer discovery cannot hear from alive. The id and name are taken the
        // way PeerDiscovery takes them - bounded, and with the name cleaned - so no host that can reach this port can
        // rewrite the name or address of a peer on the list. Only IPv4 is written, because PeerClient builds
        // "http://{address}:{port}" with no brackets and an IPv6 host would be an unusable URL for every feature.
        // An IPv4 connection on a dual-stack socket arrives IPv4-mapped, and that form is not a usable URL host either.
        if (_registry is not null && context.Connection.RemoteIpAddress is { } remote
            && IsBounded(envelope.From, MaxIdLength) && IsBounded(envelope.FromName, PeerIdentity.MaxNameLength))
        {
            var from = remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote;
            if (from.AddressFamily == AddressFamily.InterNetwork)
            {
                var address = from.ToString();
                var known = _registry.Find(envelope.From);
                if (known is null || (known.Address == address && known.Port == _port))
                    _registry.Seen(envelope.From, PeerIdentity.CleanName(envelope.FromName), address, _port);
            }
        }

        var dot = envelope.Kind.IndexOf('.');
        if (!_features.TryGetValue(envelope.Kind[..dot], out var feature))
            return Error(404, "ERR_PEER_KIND", "This peer does not handle that kind of message.");

        try
        {
            await feature.HandleAsync(envelope);
        }
        catch (ArgumentException ex)
        {
            return Error(400, "ERR_PEER_REJECTED", ex.Message);
        }
        return Results.Ok(new { received = true });
    }

    /// <summary>A field within the bounds PeerDiscovery puts on an announce: present, and not longer than the field allows.</summary>
    private static bool IsBounded(string? value, int max)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: > 0 } && trimmed.Length <= max;
    }

    private static bool IsWellFormed(PeerEnvelope e)
    {
        var dot = e.Kind?.IndexOf('.') ?? -1;
        return e.Id is { Length: > 0 and <= MaxIdLength }
            && e.From is { Length: > 0 and <= MaxIdLength }
            && e.Kind is { Length: > 2 and <= MaxKindLength }
            && dot > 0 && dot < e.Kind.Length - 1;
    }

    private static IResult Error(int status, string code, string message) =>
        Results.Json(new { error = new { code, message } }, statusCode: status);
}
