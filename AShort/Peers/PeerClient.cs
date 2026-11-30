using System.Net.Http;
using System.Net.Http.Json;

namespace AShort.Peers;

/// <summary>Delivers envelopes to peers over the LAN.</summary>
public static class PeerClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    /// <summary>Posts an envelope to a peer. Returns null when it was accepted, otherwise a readable reason.</summary>
    public static async Task<string?> SendAsync(PeerInfo peer, PeerEnvelope envelope)
    {
        try
        {
            using var response = await Http.PostAsJsonAsync(
                $"http://{peer.Address}:{peer.Port}/peer/envelope", envelope, PeerProtocol.JsonOptions);
            return response.IsSuccessStatusCode ? null : $"The peer answered {(int)response.StatusCode}.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "The peer could not be reached.";
        }
    }
}
