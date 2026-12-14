using System.IO;
using System.Text.Json;
using Renci.SshNet;
using Renci.SshNet.Common;
using Smoke.AiGateway.Models;

namespace Smoke.AiGateway.Services;

/// <summary>
/// Reads one snapshot of the gateway over SSH. The gateway listens on the server's localhost only,
/// so the only way to see it from this PC is to run the helper script there and read the JSON back.
/// One short session per snapshot keeps this stateless. Nothing is sent to the model, so looking at
/// the gateway never takes a slot; a snapshot costs a few milliseconds on the LAN plus one handshake.
/// </summary>
public static class SnapshotReader
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Runs the snapshot command and parses its JSON. Throws when the server is unreachable or answers nothing.</summary>
    public static Snapshot Read(GatewaySettings cfg)
    {
        using var cli = new SshClient(Connect(cfg));
        cli.Connect();
        try
        {
            var r = cli.RunCommand(cfg.Script);
            if (string.IsNullOrWhiteSpace(r.Result))
                throw new SshException("the snapshot script returned nothing: " + r.Error.Trim());
            return JsonSerializer.Deserialize<Snapshot>(r.Result, Json)
                ?? throw new SshException("the snapshot script did not return JSON.");
        }
        finally { cli.Disconnect(); }
    }

    /// <summary>
    /// Key auth with whatever private key is in %USERPROFILE%\.ssh, the same keys the terminal uses.
    /// A key protected by a pass phrase cannot be read without asking, so it is skipped.
    /// </summary>
    private static ConnectionInfo Connect(GatewaySettings cfg)
    {
        var sshDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        var keys = new List<PrivateKeyFile>();
        foreach (var f in new[] { "id_ed25519", "id_rsa", "id_ecdsa" })
        {
            var p = Path.Combine(sshDir, f);
            if (!File.Exists(p)) continue;
            try { keys.Add(new PrivateKeyFile(p)); }
            catch { /* pass-phrase protected key: skipped, password auth would be next */ }
        }
        var ci = new ConnectionInfo(cfg.Host, cfg.Port, cfg.User,
            keys.Count > 0 ? new AuthenticationMethod[] { new PrivateKeyAuthenticationMethod(cfg.User, keys.ToArray()) }
                           : Array.Empty<AuthenticationMethod>());
        ci.Timeout = TimeSpan.FromSeconds(15);
        return ci;
    }
}
