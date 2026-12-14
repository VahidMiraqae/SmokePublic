using System.IO;
using System.Text.Json;
using System.Threading;
using Renci.SshNet;
using Renci.SshNet.Common;
using Smoke.AiGateway.Models;

namespace Smoke.AiGateway.Services;

/// <summary>
/// Reads one snapshot of the gateway over SSH. The gateway listens on the server's localhost only,
/// so the only way to see it from this PC is to run the helper script there and read the JSON back.
/// One short session per snapshot keeps this stateless. Nothing is sent to the model, so looking at
/// the gateway never takes a slot; a snapshot costs a few milliseconds on the LAN plus one handshake.
///
/// The server's host key is trusted the first time it is seen and remembered; a later change is
/// refused. Without that, this hands the user's SSH keys to any machine that answers in place of the
/// server, and runs the configured command there.
/// </summary>
public static class SnapshotReader
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Runs the snapshot command and parses its JSON. Throws when the server is unreachable or answers nothing.</summary>
    public static Snapshot Read(GatewaySettings cfg, GatewaySettingsStore store, CancellationToken cancellation = default)
    {
        var keys = PrivateKeys();
        using var cli = new SshClient(Connect(cfg, keys));

        var changedHostKey = false;
        cli.HostKeyReceived += (_, e) =>
        {
            var printed = e.FingerPrintSHA256;
            if (string.IsNullOrEmpty(printed)) { e.CanTrust = false; return; }

            var saved = store.LoadHostKey(cfg.Host);
            if (saved is null) { store.SaveHostKey(cfg.Host, printed); e.CanTrust = true; return; }

            e.CanTrust = string.Equals(saved, printed, StringComparison.OrdinalIgnoreCase);
            if (!e.CanTrust) changedHostKey = true;
        };

        // A snapshot that stops answering has to let go of its session, or the next refresh opens
        // another one on top of it. Dropping the connection is what ends the waiting command.
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        linked.Token.Register(() => { try { cli.Disconnect(); } catch { /* the session is already gone */ } });

        cli.Connect();
        try
        {
            var command = cli.CreateCommand(cfg.Script);
            command.CommandTimeout = TimeSpan.FromSeconds(90);
            var result = command.Execute();
            linked.Token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(result))
                throw new SshException("the snapshot script returned nothing: " + command.Error.Trim());
            return JsonSerializer.Deserialize<Snapshot>(result, Json)
                ?? throw new SshException("the snapshot script did not return JSON.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (changedHostKey)
                throw new SshException($"the host key of {cfg.Host} is not the one Smoke saved. If the server really " +
                    $"changed its key, remove its line from {store.HostKeyPath} and read the gateway again.");
            if (cancellation.IsCancellationRequested)
                throw new OperationCanceledException($"{cfg.Host} stopped answering during the snapshot.", ex);
            throw;
        }
        finally { cli.Disconnect(); }
    }

    /// <summary>
    /// Key auth with whatever private key is in %USERPROFILE%\.ssh, the same keys the terminal uses.
    /// A key protected by a pass phrase cannot be read without asking, so it is skipped - and the reason
    /// is said out loud instead of being left as a bare authentication failure.
    /// </summary>
    private static PrivateKeyFile[] PrivateKeys()
    {
        var sshDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        var keys = new List<PrivateKeyFile>();
        var locked = 0;
        foreach (var f in new[] { "id_ed25519", "id_rsa", "id_ecdsa" })
        {
            var p = Path.Combine(sshDir, f);
            if (!File.Exists(p)) continue;
            try { keys.Add(new PrivateKeyFile(p)); }
            catch { locked++; /* pass-phrase protected key: skipped */ }
        }

        if (keys.Count > 0) return keys.ToArray();
        throw new SshException(locked > 0
            ? $"the {locked} SSH key(s) in your .ssh folder are protected by a pass phrase, which Smoke cannot unlock. " +
              "Use a key without a pass phrase, or an SSH agent Smoke can reach."
            : "no id_ed25519, id_rsa or id_ecdsa key was found in your .ssh folder.");
    }

    private static ConnectionInfo Connect(GatewaySettings cfg, PrivateKeyFile[] keys)
    {
        var ci = new ConnectionInfo(cfg.Host, cfg.Port, cfg.User,
            new AuthenticationMethod[] { new PrivateKeyAuthenticationMethod(cfg.User, keys) });
        ci.Timeout = TimeSpan.FromSeconds(15);
        return ci;
    }
}
