using System.IO;
using System.Text.Json;
using System.Threading;
using Renci.SshNet;
using Renci.SshNet.Common;
using Smoke.AiGateway.Models;
using Smoke.Data;

namespace Smoke.AiGateway.Services;

/// <summary>
/// Reads one snapshot of the gateway over SSH. The gateway listens on the server's localhost only,
/// so the only way to see it from this PC is to run the helper script there and read the JSON back.
/// One short session per snapshot keeps this stateless. Nothing is sent to the model, so looking at
/// the gateway never takes a slot; a snapshot costs a few milliseconds on the LAN plus one handshake.
///
/// Two accounts, each with its own Vault entry, and each signs in the same two ways: the reader
/// account (aiwho) runs the snapshot script and nothing else, and the settings account (aiops) runs
/// the settings commands (admission, strata flags, image service unit) and no snapshot. The ways are
/// the account's Vault password (so any PC reads the gateway with no key of its own), or the key
/// files in %USERPROFILE%\.ssh. A stored password settles it - the keys are not tried as well, so a
/// failure says what actually failed. The server script enforces the split: each account is refused
/// the commands belonging to the other.
///
/// The server's host key is trusted the first time it is seen and remembered; a later change is
/// refused. Without that, this hands the user's SSH keys or password to any machine that answers in
/// place of the server, and runs the configured command there.
/// </summary>
public static class SnapshotReader
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>How this PC would sign in, without signing in: which account, and by which method.</summary>
    public sealed record SignIn(string User, string Via, bool HasKeys, int LockedKeys)
    {
        public const string Vault = "vault", Keys = "keys", None = "none";
        public bool WithPassword => Via == Vault;
        public bool AnyWay => Via != None;
    }

    public static SignIn ResolveSignIn(GatewaySettings cfg) => Authenticate(cfg, cfg.VaultEntry, cfg.User).Info;

    /// <summary>How this PC would sign in as the settings account, without signing in: the same rule
    /// as <see cref="ResolveSignIn"/>, over the settings account's own Vault entry.</summary>
    public static SignIn ResolveSettingsSignIn(GatewaySettings cfg) => Authenticate(cfg, cfg.OpsVaultEntry, cfg.OpsUser).Info;

    /// <summary>Runs the snapshot command and parses its JSON. Throws when the server is unreachable or answers nothing.</summary>
    public static Snapshot Read(GatewaySettings cfg, GatewaySettingsStore store, CancellationToken cancellation = default)
    {
        var result = Run(cfg, store, cfg.Script, 90, "the snapshot script", settings: false, cancellation);
        return JsonSerializer.Deserialize<Snapshot>(result, Json)
            ?? throw new SshException("the snapshot script did not return JSON.");
    }

    /// <summary>
    /// Runs one settings command - admission, strata or imagegen - and returns its stdout. These run
    /// as the settings account, not the reader account: the server refuses the reader for every write
    /// and refuses the settings account the snapshot, so the sign-in decides what the command may do.
    /// </summary>
    public static string RunCommand(GatewaySettings cfg, GatewaySettingsStore store, string command,
        CancellationToken cancellation = default)
        => Run(cfg, store, command, 60, "the settings command", settings: true, cancellation);

    /// <summary>The one SSH session behind both reads and changes: one short connection per call,
    /// signed in as the reader account for the snapshot and as the settings account for commands.</summary>
    private static string Run(GatewaySettings cfg, GatewaySettingsStore store, string commandText,
        int timeoutSeconds, string what, bool settings, CancellationToken cancellation)
    {
        var (info, methods) = settings
            ? Authenticate(cfg, cfg.OpsVaultEntry, cfg.OpsUser)
            : Authenticate(cfg, cfg.VaultEntry, cfg.User);
        if (!info.AnyWay) throw new SshException(CannotSignIn(cfg, info, settings ? cfg.OpsVaultEntry : cfg.VaultEntry, settings));

        using var cli = new SshClient(Connect(cfg, info.User, methods));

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

        // A command that stops answering has to let go of its session, or the next one opens
        // another on top of it. Dropping the connection is what ends the waiting command.
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        linked.Token.Register(() => { try { cli.Disconnect(); } catch { /* the session is already gone */ } });

        cli.Connect();
        var command = cli.CreateCommand(commandText);
        command.CommandTimeout = TimeSpan.FromSeconds(timeoutSeconds);
        try
        {
            var result = command.Execute();
            linked.Token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(result))
                throw new SshException($"{what} returned nothing: " + command.Error.Trim());
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (changedHostKey)
                throw new SshException($"the host key of {cfg.Host} is not the one Smoke saved. If the server really " +
                    $"changed its key, remove its line from {store.HostKeyPath} and read the gateway again.");
            if (cancellation.IsCancellationRequested)
                throw new OperationCanceledException($"{cfg.Host} stopped answering during {what}.", ex);
            if (command.Error.Trim().Length > 0)
                throw new SshException($"{what} failed: " + command.Error.Trim());
            throw;
        }
        finally { cli.Disconnect(); }
    }

    /// <summary>
    /// The rule on its own, with everything it needs already counted: no Vault, no file system, so the
    /// three cases that make the page lie can be tested without a server. A stored password decides for
    /// the Vault account and its username wins over the one in the settings; without a password it is
    /// the keys; with neither there is no way to sign in, and that has to be said.
    /// </summary>
    public static SignIn DecideSignIn(string settingsUser, string entry,
        (string? Username, string? Secret, string? Url)? vault, int keyCount, int lockedKeys)
    {
        var user = string.IsNullOrWhiteSpace(vault?.Username) ? settingsUser : vault!.Value.Username!.Trim();
        var via = !string.IsNullOrEmpty(vault?.Secret) ? SignIn.Vault : keyCount > 0 ? SignIn.Keys : SignIn.None;
        return new SignIn(user, via, keyCount > 0, lockedKeys);
    }

    /// <summary>
    /// Gathers what <see cref="DecideSignIn"/> needs for one account: the Vault entry named for it,
    /// and the keys - and only looks at the keys when no password has already settled it.
    /// </summary>
    private static (SignIn Info, List<AuthenticationMethod> Methods) Authenticate(GatewaySettings cfg, string entryName, string account)
    {
        var entry = (entryName ?? string.Empty).Trim();
        var vault = entry.Length == 0 ? null : VaultStore.RevealByName(entry);

        var keys = new List<PrivateKeyFile>();
        var locked = 0;
        if (string.IsNullOrEmpty(vault?.Secret)) keys = KeyFiles(out locked);

        var info = DecideSignIn(account, entry, vault, keys.Count, locked);

        var methods = new List<AuthenticationMethod>();
        if (info.WithPassword) methods.Add(new PasswordAuthenticationMethod(info.User, vault!.Value.Secret!));
        else if (keys.Count > 0) methods.Add(new PrivateKeyAuthenticationMethod(info.User, keys.ToArray()));
        return (info, methods);
    }

    private static string CannotSignIn(GatewaySettings cfg, SignIn who, string entry, bool settings) =>
        $"There is no way to sign in to {cfg.Host} as {who.User}: " +
        (string.IsNullOrWhiteSpace(entry)
            ? "no Vault entry is set"
            : $"the Vault entry '{entry.Trim()}' has no password") +
        (who.LockedKeys > 0
            ? $", and the {who.LockedKeys} key(s) in your .ssh folder are protected by a pass phrase, which Smoke cannot unlock."
            : " and no id_ed25519, id_rsa or id_ecdsa key was found in your .ssh folder.") +
        (settings
            ? " Press Connect in the Settings account panel on the Settings tab: the settings account and its password are kept in Smoke's Vault."
            : " Press Connect on the Settings tab: the account and its password are kept in Smoke's Vault.");

    /// <summary>
    /// The private keys in %USERPROFILE%\.ssh, the same keys the terminal uses. A key protected by a
    /// pass phrase cannot be read without asking, so it is skipped and counted instead - the reason is
    /// said out loud rather than left as a bare authentication failure.
    /// </summary>
    private static List<PrivateKeyFile> KeyFiles(out int locked)
    {
        var sshDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        var keys = new List<PrivateKeyFile>();
        locked = 0;
        foreach (var f in new[] { "id_ed25519", "id_rsa", "id_ecdsa" })
        {
            var p = Path.Combine(sshDir, f);
            if (!File.Exists(p)) continue;
            try { keys.Add(new PrivateKeyFile(p)); } catch { locked++; }
        }
        return keys;
    }

    private static ConnectionInfo Connect(GatewaySettings cfg, string user, List<AuthenticationMethod> methods)
    {
        var ci = new ConnectionInfo(cfg.Host, cfg.Port, user, methods.ToArray());
        ci.Timeout = TimeSpan.FromSeconds(15);
        return ci;
    }
}
