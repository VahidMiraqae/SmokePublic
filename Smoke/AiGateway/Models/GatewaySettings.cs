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

    public string Host { get; set; } = "192.168.1.31";
    public int Port { get; set; } = 22;

    /// <summary>
    /// The SSH account. It only needs to read the gateway: on the AI server that is <c>aiwho</c>,
    /// which can run the snapshot script and nothing else, or <c>aiadmin</c> when signing in with a key.
    /// </summary>
    public string User { get; set; } = "aiadmin";

    /// <summary>
    /// Vault entry whose username and password sign in to the gateway. This is what lets any PC read
    /// the gateway without an SSH key: one entry, one password. Empty means sign in with the keys only.
    /// </summary>
    public string VaultEntry { get; set; } = DefaultVaultEntry;

    /// <summary>Command that prints one snapshot JSON, run through the shell on the server.</summary>
    public string Script { get; set; } = "python3 /opt/ai/strata/ai-who-snap.py";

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
        if (!string.IsNullOrWhiteSpace(input.Script)) Script = input.Script.Trim();
        IntervalSeconds = input.SafeIntervalSeconds();
        TrafficMinutes = input.SafeTrafficMinutes();
    }
}

/// <summary>
/// Who last used a slot. Kept between refreshes so an idle slot still shows the client
/// that is most likely to come back to it, and so a slot that starts again right after
/// its own cache is recognised as the same conversation.
/// </summary>
public sealed record SlotOwner(int Slot, string Name, GuessLevel Level, DateTime At);
