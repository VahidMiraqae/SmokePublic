using System.Net.Http;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Smoke.Data;
using Smoke.Sync;

namespace Smoke.Web.Controllers;

public sealed record SyncSectionsRequest(List<string>? Sections);
public sealed record SyncConnectRequest(string? Target);
public sealed record SyncNameRequest(string? Name);
public sealed record SyncResolveRequest(string? Section, bool UseGitHub);

/// <summary>Keeps chosen data sections in a private GitHub repository, using the GitHub login already on this PC.</summary>
[ApiController]
public class SyncController : ControllerBase
{
    private readonly DataSync _sync;

    public SyncController(DataSync sync) => _sync = sync;

    [HttpGet("/api/sync")]
    public IActionResult Status() => Ok(State());

    [HttpGet("/api/sync/accounts")]
    public async Task<IActionResult> Accounts()
    {
        try
        {
            return Ok(new { accounts = await DataSync.AccountsAsync() });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = new { message = ex.Message } }); }
    }

    [HttpPut("/api/sync/sections")]
    public Task<IActionResult> SaveSections([FromBody] SyncSectionsRequest r) =>
        Run(() => _sync.SetSectionsAsync(r.Sections ?? new List<string>()));

    [HttpPost("/api/sync/connect")]
    public Task<IActionResult> Connect([FromBody] SyncConnectRequest r) =>
        Run(() => _sync.ConnectAsync(r.Target ?? string.Empty));

    [HttpPost("/api/sync/disconnect")]
    public Task<IActionResult> Disconnect() => Run(() => _sync.DisconnectAsync());

    [HttpPost("/api/sync/signin")]
    public Task<IActionResult> SignIn() => Run(DataSync.SignInAsync);

    [HttpPost("/api/sync/resolve")]
    public Task<IActionResult> Resolve([FromBody] SyncResolveRequest r) =>
        Run(() => _sync.ResolveAsync(r.Section ?? string.Empty, r.UseGitHub));

    /// <summary>The workspaces of the connected GitHub account, and which of them this PC has loaded.</summary>
    [HttpGet("/api/sync/workspaces")]
    public async Task<IActionResult> RemoteWorkspaces()
    {
        try
        {
            var items = await _sync.ListWorkspacesAsync();
            var active = DataWorkspaces.ActiveRemoteId;
            return Ok(new
            {
                items = items.Select(w => new
                {
                    id = w.Id,
                    name = w.Name,
                    active = w.Id == active,
                    loaded = DataWorkspaces.FindByRemoteId(w.Id) is not null,
                }),
            });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = new { message = ex.Message } }); }
        catch (HttpRequestException ex) { return StatusCode(502, new { error = new { message = ex.Message } }); }
        catch (JsonException ex) { return StatusCode(502, new { error = new { message = "GitHub returned data Smoke cannot read: " + ex.Message } }); }
        catch (TaskCanceledException) { return StatusCode(502, new { error = new { message = "GitHub did not answer in time. Try again." } }); }
    }

    /// <summary>Loads a GitHub workspace on this PC, then restarts Smoke into it.</summary>
    [HttpPost("/api/sync/workspaces/{id}/load")]
    public async Task<IActionResult> Load(string id)
    {
        var result = await RunThenRestart(() => _sync.LoadAsync(id));
        return result;
    }

    /// <summary>Creates an empty GitHub workspace and loads it on this PC.</summary>
    [HttpPost("/api/sync/workspaces")]
    public async Task<IActionResult> Create([FromBody] SyncNameRequest r) =>
        await RunThenRestart(() => _sync.CreateAsync(r.Name ?? string.Empty));

    /// <summary>Publishes this PC's active workspace as a new GitHub workspace.</summary>
    [HttpPost("/api/sync/workspaces/publish")]
    public Task<IActionResult> Publish([FromBody] SyncNameRequest r) =>
        Run(() => _sync.PublishAsync(r.Name ?? string.Empty));

    [HttpPut("/api/sync/workspaces/{id}")]
    public Task<IActionResult> Rename(string id, [FromBody] SyncNameRequest r) =>
        Run(() => _sync.RenameAsync(id, r.Name ?? string.Empty));

    [HttpDelete("/api/sync/workspaces/{id}")]
    public Task<IActionResult> Delete(string id) =>
        Run(() => _sync.DeleteAsync(id));

    private async Task<IActionResult> RunThenRestart(Func<Task<string>> action)
    {
        try
        {
            await action();
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = new { message = ex.Message } }); }
        catch (HttpRequestException ex) { return StatusCode(502, new { error = new { message = ex.Message } }); }
        catch (JsonException ex) { return StatusCode(502, new { error = new { message = "GitHub returned data Smoke cannot read: " + ex.Message } }); }
        catch (TaskCanceledException) { return StatusCode(502, new { error = new { message = "GitHub did not answer in time. Try again." } }); }
        App.RestartSmoke();
        return Ok(State());
    }

    private async Task<IActionResult> Run(Func<Task> action)
    {
        try
        {
            await action();
            return Ok(State());
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = new { message = ex.Message } }); }
        catch (HttpRequestException ex) { return StatusCode(502, new { error = new { message = ex.Message } }); }
        catch (JsonException ex) { return StatusCode(502, new { error = new { message = "GitHub returned data Smoke cannot read: " + ex.Message } }); }
        catch (TaskCanceledException) { return StatusCode(502, new { error = new { message = "GitHub did not answer in time. Try again." } }); }
    }

    private object State()
    {
        var config = DataSync.LoadConfig();
        return new
        {
            gitInstalled = DataSync.GitInstalled(),
            connected = !string.IsNullOrEmpty(config.Owner),
            login = config.Owner,
            repo = DataWorkspaces.SyncRepo,
            linked = DataWorkspaces.ActiveRemoteId != null,
            config.Sections,
            config.LastSync,
            conflicts = _sync.Conflicts,
            lastError = _sync.LastError,
            available = DataSync.AvailableSections()
                .Select(k => new { key = k, label = DataSync.Describe(k).Label, description = DataSync.Describe(k).Description })
                .OrderBy(s => s.label, StringComparer.OrdinalIgnoreCase),
        };
    }
}
