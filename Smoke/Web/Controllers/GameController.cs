using Smoke.Peers;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

public sealed record CreateRaceRequest(string? Difficulty);
public sealed record NotifyPeerRequest(string? PeerId);
public sealed record RaceProgressRequest(int Revealed, int Safe, int Hits, bool Finished, long ElapsedMs, long Score, bool Failed = false);

/// <summary>
/// Minesweeper races between peers, as used by the Minesweeper page. Like the messaging routes, these are not in the LAN
/// allowlist. Peers talk to each other through <see cref="GameFeature"/>.
/// </summary>
[ApiController]
public class GameController : ControllerBase
{
    private readonly GameFeature _game;

    public GameController(GameFeature game) => _game = game;

    [HttpGet("/api/game/state")]
    public IActionResult State() => Ok(_game.State());

    [HttpPost("/api/game/races")]
    public Task<IActionResult> Create([FromBody] CreateRaceRequest request) =>
        Run(() => { _game.Create(request.Difficulty ?? string.Empty); return Task.CompletedTask; });

    [HttpPost("/api/game/races/notify")]
    public Task<IActionResult> Notify([FromBody] NotifyPeerRequest request) =>
        Run(() => _game.NotifyAsync(request.PeerId ?? string.Empty));

    [HttpPost("/api/game/races/start")]
    public Task<IActionResult> Start() => Run(() => _game.StartNowAsync());

    [HttpPost("/api/game/races/cancel")]
    public Task<IActionResult> Cancel() => Run(() => _game.CancelAsync());

    [HttpPost("/api/game/races/progress")]
    public Task<IActionResult> Progress([FromBody] RaceProgressRequest request) =>
        Run(() => _game.ReportProgressAsync(new GameFeature.PlayerProgress(request.Revealed, request.Safe, request.Hits, request.Finished, request.ElapsedMs, request.Score, request.Failed)));

    [HttpPost("/api/game/races/dismiss")]
    public Task<IActionResult> Dismiss() => Run(() => { _game.DismissRace(); return Task.CompletedTask; });

    [HttpPost("/api/game/races/{lobbyId}/join")]
    public Task<IActionResult> Join(string lobbyId) => Run(() => _game.JoinAsync(lobbyId));

    private async Task<IActionResult> Run(Func<Task> action)
    {
        try
        {
            await action();
            return Ok(_game.State());
        }
        catch (KeyNotFoundException ex) { return NotFound(Error(ex.Message)); }
        catch (ArgumentException ex) { return BadRequest(Error(ex.Message)); }
        catch (InvalidOperationException ex) { return Conflict(Error(ex.Message)); }
    }

    private static object Error(string message) => new { error = new { message } };
}
