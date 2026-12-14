namespace Smoke.AiGateway.Models;

/// <summary>
/// Where the AI gateway is and how often to look at it. Saved under
/// %AppData%\Smoke\AiGateway\settings.json. SSH always uses the key files in %USERPROFILE%\.ssh.
/// </summary>
public sealed class GatewaySettings
{
    public string Host { get; set; } = "192.168.1.31";
    public int Port { get; set; } = 22;

    /// <summary>SSH user. It only needs to read the gateway (sudo for the HAProxy socket is enough for aiadmin).</summary>
    public string User { get; set; } = "aiadmin";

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
