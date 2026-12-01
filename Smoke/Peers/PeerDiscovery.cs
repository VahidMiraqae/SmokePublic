using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using Smoke.Services;

namespace Smoke.Peers;

/// <summary>
/// Finds peers on the LAN. Every few seconds this instance broadcasts an announce packet (id, name, peer port)
/// on UDP port 5256 and listens for the others. A peer silent for 15 seconds drops off the list.
/// </summary>
public sealed class PeerDiscovery : IAsyncDisposable
{
    public const int Port = 5256;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ErrorBackoff = TimeSpan.FromSeconds(1);

    private readonly PeerIdentity _identity;
    private readonly PeerRegistry _registry;
    private UdpClient? _udp;
    private CancellationTokenSource? _cts;
    private Task? _sendLoop;
    private Task? _receiveLoop;
    private int _httpPort;
    private volatile IPAddress[] _targets = Array.Empty<IPAddress>();

    public PeerDiscovery(PeerIdentity identity, PeerRegistry registry)
    {
        _identity = identity;
        _registry = registry;
    }

    public bool IsRunning => _udp is not null;
    public string? LastError { get; private set; }

    /// <param name="httpPort">Port of the peer listener, announced so others know where to send envelopes.</param>
    public void Start(int httpPort)
    {
        if (_udp is not null) return;
        try
        {
            _udp = new UdpClient(new IPEndPoint(IPAddress.Any, Port)) { EnableBroadcast = true };
        }
        catch (Exception ex)
        {
            LastError = $"Could not look for peers on UDP port {Port}: {ex.Message}";
            return;
        }

        LastError = null;
        _httpPort = httpPort;
        _targets = BroadcastTargets().ToArray();
        NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;
        _cts = new CancellationTokenSource();
        var udp = _udp;
        _sendLoop = Task.Run(() => SendLoopAsync(udp, _cts.Token));
        _receiveLoop = Task.Run(() => ReceiveLoopAsync(udp, _cts.Token));
    }

    private async Task SendLoopAsync(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(
                    new PeerAnnounce(_identity.Id, _identity.Name, _httpPort), PeerProtocol.JsonOptions);
                foreach (var target in _targets)
                    await udp.SendAsync(bytes, bytes.Length, new IPEndPoint(target, Port));
            }
            catch (ObjectDisposedException) when (ct.IsCancellationRequested || _udp is null) { return; }
            catch (Exception ex)
            {
                // A network that went away or changed is retried on the next tick. Other failures are logged, and the loop keeps running.
                ErrorLog.WriteOnce("PeerDiscovery announce", ex);
            }

            try { await Task.Delay(Interval, ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task ReceiveLoopAsync(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var packet = await udp.ReceiveAsync(ct);
                Handle(packet);
            }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (Exception ex)
            {
                // Back off so a persistent socket error does not spin, then keep listening.
                ErrorLog.WriteOnce("PeerDiscovery receive", ex);
                try { await Task.Delay(ErrorBackoff, ct); }
                catch (OperationCanceledException) { return; }
            }
        }
    }

    private void OnNetworkAddressChanged(object? sender, EventArgs e)
    {
        try { _targets = BroadcastTargets().ToArray(); }
        catch (Exception ex) { ErrorLog.Write("PeerDiscovery network change", ex); }
    }

    private void Handle(UdpReceiveResult packet)
    {
        PeerAnnounce? announce;
        try { announce = JsonSerializer.Deserialize<PeerAnnounce>(packet.Buffer, PeerProtocol.JsonOptions); }
        catch (JsonException) { return; }

        if (announce is null || announce.V != 1) return;
        if (string.IsNullOrEmpty(announce.Id) || announce.Id.Length > 64 || announce.Id == _identity.Id) return;
        if (announce.Port is < 1 or > 65535) return;

        _registry.Seen(announce.Id, PeerIdentity.CleanName(announce.Name), packet.RemoteEndPoint.Address.ToString(), announce.Port);
    }

    /// <summary>The directed broadcast address of each active IPv4 network, so an announce leaves on every LAN.</summary>
    internal static IEnumerable<IPAddress> BroadcastTargets()
    {
        var targets = new HashSet<IPAddress> { IPAddress.Broadcast };
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var prefix = unicast.PrefixLength;
                if (prefix is < 0 or > 32) continue;

                var hostMask = prefix >= 32 ? 0u : uint.MaxValue >> prefix;
                var bytes = unicast.Address.GetAddressBytes();
                for (var i = 0; i < 4; i++) bytes[i] |= (byte)(hostMask >> (24 - 8 * i));
                targets.Add(new IPAddress(bytes));
            }
        }
        return targets;
    }

    public async ValueTask DisposeAsync()
    {
        NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
        _cts?.Cancel();
        _udp?.Close(); // Unblocks the receive loop.
        _udp = null;
        if (_sendLoop is not null) { try { await _sendLoop; } catch { } }
        if (_receiveLoop is not null) { try { await _receiveLoop; } catch { } }
        _cts?.Dispose();
        _cts = null;
    }
}
