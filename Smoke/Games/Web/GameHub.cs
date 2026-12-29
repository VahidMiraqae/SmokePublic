using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Smoke.Games.Battleship;
using Smoke.Games.Chess;
using Smoke.Games.Lan;
using Smoke.Games.Solo;
using Smoke.Peers;
using Smoke.Services;

namespace Smoke.Games.Web;

/// <summary>What the local browser can do. Methods that can fail return a message to show, or null on success.</summary>
public sealed class GameHub(LanService lan, SoloService solo, SoloBattleService battle, SoloFourService four) : Hub
{
    public override Task OnConnectedAsync() { lan.PageOpened(Context.ConnectionId); return Task.CompletedTask; }
    public override Task OnDisconnectedAsync(Exception? exception) { lan.PageClosed(Context.ConnectionId); return Task.CompletedTask; }

    /// <summary>Whether the player is looking at this page, and at which network game. Without it they are told by a notification.</summary>
    public void LookedAt(bool active, Guid? game) => lan.PageLookedAt(Context.ConnectionId, active, game);

    public void Rename(string name) => lan.Rename(name);
    public Task<string?> AddPeer(string address) => lan.AddPeerAsync(address);
    public Task<string?> Challenge(Guid peerId, string game, string color) => lan.ChallengeAsync(peerId, game, color);
    public Task CancelChallenge() => lan.CancelChallengeAsync();
    public Task<string?> AnswerChallenge(Guid gameId, bool accept) => lan.AnswerChallengeAsync(gameId, accept);

    public string? LanMove(string move) => lan.Move(move);
    public string? LanResign() => lan.Resign();
    public string? LanOfferDraw() => lan.OfferDraw();
    public string? LanAnswerDraw(bool accept) => lan.AnswerDraw(accept);
    public string? LanPlaceFleet(Ship[] fleet) => lan.PlaceFleet(fleet);
    public string? LanShoot(int cell) => lan.Shoot(cell);
    public string? LanDrop(int column) => lan.Drop(column);
    public string? LanOpen(Guid gameId) => lan.OpenGame(gameId);
    public void LanLeave() => lan.LeaveGame();

    public void SoloStart(string color, Level level) => solo.Start(color, level);
    public string? SoloMove(string move) => solo.Move(move);
    public void SoloUndo() => solo.Undo();
    public void SoloResign() => solo.Resign();

    public void BattleStart(Level level) => battle.Start(level);
    public string? BattlePlaceFleet(Ship[] fleet) => battle.Place(fleet);
    public string? BattleShoot(int cell) => battle.Shoot(cell);
    public void BattleResign() => battle.Resign();

    public void FourStart(string first, Level level) => four.Start(first, level);
    public string? FourDrop(int column) => four.Drop(column);
    public void FourUndo() => four.Undo();
    public void FourResign() => four.Resign();
}

/// <summary>Sends the complete state to every open tab whenever anything changes.</summary>
public sealed class StateBroadcaster(StateSignal signal, LanService lan, SoloService solo, SoloBattleService battle, SoloFourService four, PeerIdentity profile, IHubContext<GameHub> hub) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var _ in signal.Changes(stoppingToken))
            {
                // One update that fails is logged and skipped: this service runs for the whole session, so a throw
                // here would leave the games page frozen on its last state instead of only losing one update.
                try
                {
                    var (peers, incoming, outgoing, game, lanBattle, lanFour, games, busy) = lan.Snapshot();
                    var state = new AppState(profile.Name, peers, incoming, outgoing, game, lanBattle, lanFour, games, busy, solo.Snapshot(), battle.Snapshot(), four.Snapshot(), signal.LastNotice, signal.DiscoveryError);
                    await hub.Clients.All.SendAsync("state", state, stoppingToken);
                }
                // ASP.NET logging is cleared in Smoke's hosts, so the failure goes to Smoke's own error log.
                catch (Exception e) when (!stoppingToken.IsCancellationRequested) { ErrorLog.Write("games state", e); }
            }
        }
        catch (OperationCanceledException) { }
    }
}
