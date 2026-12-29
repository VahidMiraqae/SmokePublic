namespace Smoke.AiGateway.Models;

/// <summary>
/// Where the AI gateway is and how often to look at it. Saved under
/// %AppData%\Smoke\AiGateway\settings.json. The password is never saved here: it is the secret of a
/// Vault entry (see <see cref="VaultEntry"/>), or SSH falls back to the key files in %USERPROFILE%\.ssh.
/// </summary>
public sealed class GatewaySettings
{
    /// <summary>Name of the Vault entry that holds the gateway reader account.</summary>
    public const string DefaultVaultEntry = "AI gateway";

    /// <summary>The account on the AI server that may only run the snapshot script.</summary>
    public const string ReaderUser = "aiwho";

    /// <summary>Name of the Vault entry that holds the settings account.</summary>
    public const string DefaultOpsVaultEntry = "AI gateway ops";

    /// <summary>
    /// The account on the AI server that may only run the settings command: admission (operator IPs,
    /// shared cap), the strata engine's flags, and the image service's unit. It cannot read the
    /// snapshot, and the reader account cannot change anything - the server script refuses both.
    /// </summary>
    public const string SettingsUser = "aiops";

    /// <summary>The account the key files in %USERPROFILE%\.ssh normally belong to.</summary>
    public const string DefaultUser = "aiadmin";

    // Empty until it is typed: the page asks for the server and keeps its save button disabled until then.
    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;

    /// <summary>
    /// The SSH account that reads: it runs the snapshot script and nothing else. On the AI server that
    /// is <c>aiwho</c>; the settings command refuses it. <c>aiadmin</c> works when signing in with a key.
    /// </summary>
    public string User { get; set; } = DefaultUser;

    /// <summary>
    /// The SSH account that changes settings: admission (operator IPs, shared cap), the strata engine's
    /// flags, and the image service's unit. On the AI server that is <c>aiops</c>, which the snapshot
    /// refuses. It has its own Vault entry, so the watching account never holds the writing password.
    /// </summary>
    public string OpsUser { get; set; } = SettingsUser;

    /// <summary>
    /// Vault entry whose username and password sign in as the settings account. Empty means no settings
    /// account is set up: the page can still watch, but every write is refused with this reason.
    /// </summary>
    public string OpsVaultEntry { get; set; } = DefaultOpsVaultEntry;

    /// <summary>
    /// The account the .ssh keys are for, kept so that leaving the Vault entry again goes back to the
    /// account that actually works here instead of the reader account a Vault sign-in replaced.
    /// </summary>
    public string KeyUser { get; set; } = DefaultUser;

    /// <summary>
    /// Vault entry whose username and password sign in to the gateway. This is what lets any PC read
    /// the gateway without an SSH key: one entry, one password. Empty means sign in with the keys only.
    /// </summary>
    public string VaultEntry { get; set; } = DefaultVaultEntry;

    /// <summary>Command that prints one snapshot JSON, run through the shell on the server.</summary>
    public string Script { get; set; } = "python3 /opt/ai-gateway/snapshot.py";

    /// <summary>How often the AI gateway page refreshes itself, in seconds. 0 turns auto-refresh off.</summary>
    public int IntervalSeconds { get; set; } = 10;

    /// <summary>Window of the per-client traffic table, in minutes.</summary>
    public int TrafficMinutes { get; set; } = 20;

    public int SafeIntervalSeconds() => IntervalSeconds <= 0 ? 0 : Math.Max(2, IntervalSeconds);
    public int SafeTrafficMinutes() => Math.Clamp(TrafficMinutes <= 0 ? 20 : TrafficMinutes, 1, 720);

    /// <summary>Copies the incoming values over the saved ones, keeping the defaults for anything empty.</summary>
    public void ApplyFrom(GatewaySettings input)
    {
        if (!string.IsNullOrWhiteSpace(input.Host)) Host = input.Host.Trim();
        if (input.Port > 0) Port = input.Port;
        if (!string.IsNullOrWhiteSpace(input.User)) User = input.User.Trim();
        // A missing Vault entry means "keys only" - the page sends "" on purpose, so this one is copied as it is.
        if (input.VaultEntry != null) VaultEntry = input.VaultEntry.Trim();
        if (!string.IsNullOrWhiteSpace(input.OpsUser)) OpsUser = input.OpsUser.Trim();
        if (input.OpsVaultEntry != null) OpsVaultEntry = input.OpsVaultEntry.Trim();
        if (!string.IsNullOrWhiteSpace(input.KeyUser)) KeyUser = input.KeyUser.Trim();
        if (!string.IsNullOrWhiteSpace(input.Script)) Script = input.Script.Trim();
        IntervalSeconds = input.SafeIntervalSeconds();
        TrafficMinutes = input.SafeTrafficMinutes();
    }

    /// <summary>Signs in with a Vault entry from now on, remembering which account the keys here are for.</summary>
    public void SignInWithVault(string entry, string user)
    {
        if (VaultEntry.Length == 0) KeyUser = User;
        VaultEntry = entry.Trim();
        if (!string.IsNullOrWhiteSpace(user)) User = user.Trim();
    }

    /// <summary>
    /// Signs in with the .ssh keys from now on. An empty account means the one the keys belong to,
    /// not the reader account the Vault sign-in had put in <see cref="User"/>.
    /// </summary>
    public void SignInWithKeys(string user)
    {
        VaultEntry = "";
        User = string.IsNullOrWhiteSpace(user) ? KeyUser : user.Trim();
    }

    /// <summary>Signs in as the settings account with a Vault entry from now on. The reader account and
    /// its entry are untouched: watching and changing are separate sign-ins.</summary>
    public void SignInWithSettingsVault(string entry, string user)
    {
        OpsVaultEntry = entry.Trim();
        if (!string.IsNullOrWhiteSpace(user)) OpsUser = user.Trim();
    }

    /// <summary>Signs in as the settings account with the .ssh keys from now on: no Vault entry, and
    /// the keys are tried for the account named here, or for the settings account already in
    /// <see cref="OpsUser"/>. Unlike the reader, this never replaces another account's name.</summary>
    public void SignInWithSettingsKeys(string user)
    {
        OpsVaultEntry = "";
        if (!string.IsNullOrWhiteSpace(user)) OpsUser = user.Trim();
    }
}

/// <summary>
/// Who last used a slot. Kept between refreshes so an idle slot still shows the client
/// that is most likely to come back to it, and so a slot that starts again right after
/// its own cache is recognised as the same conversation. A client with no socket open
/// cannot be running anywhere, so the builder drops the memory at the next read.
/// </summary>
public sealed record SlotOwner(int Slot, string Name, GuessLevel Level, DateTime At);
