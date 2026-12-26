using Smoke.Peers;

namespace Smoke.Games.Lan;

public static class Protocol
{
    /// <summary>Raise when messages change shape; instances only see others with the same version.</summary>
    public const int Version = 4;
    // These messages travel inside Smoke's peer envelopes (Smoke/Games/Lan/PeerTransport.cs), so there is no standalone app name of our own any more.
    public const string App = "smoke-games";
    // The same cap Smoke puts on a peer's name (Smoke.Peers.PeerIdentity), so the games' lobby and the peer chat
    // show one name for a player rather than two lengths of it.
    public const int MaxNameLength = PeerIdentity.MaxNameLength;

    public static string CleanName(string? name)
    {
        var clean = new string([.. (name ?? "").Where(c => !char.IsControl(c))]).Trim();
        if (clean.Length > MaxNameLength) clean = clean[..MaxNameLength].Trim();
        return clean.Length == 0 ? "Player" : clean;
    }
}

public static class PeerStatus
{
    public const string Available = "available", Playing = "playing", Away = "away", Offline = "offline";
}

/// <summary>What an instance says about itself, by UDP broadcast and by HTTP hello.</summary>
public sealed record Announcement(string App, int Version, Guid Id, string Name, int Port, string Status);

/// <summary>ChallengerColor "white" means that the challenger goes first, in every game.</summary>
public sealed record ChallengeRequest(Guid GameId, string Token, Announcement From, string ChallengerColor, string Game);
public sealed record ChallengeReply(Guid GameId, string Token, bool Accepted);
public sealed record ChallengeCancel(Guid GameId, string Token);

/// <summary>One player's side of the record. Values only ever grow, so merging in any order gives the same result.</summary>
public sealed record SideRecord(int Offers = 0, int Answered = 0, bool DrawAccepted = false, bool Resigned = false);

/// <summary>Everything one player may tell about the game. Safe to send repeatedly. Battle is set for Battleship, Four for Connect Four, the others for chess.</summary>
public sealed record GameSync(Guid GameId, string Token, string[]? Moves = null, SideRecord? Side = null, BattleRecord? Battle = null, FourRecord? Four = null);
