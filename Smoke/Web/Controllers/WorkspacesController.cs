using System.Net.Http;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Smoke.Data;
using Smoke.Notes;
using Smoke.Shortcuts;
using Smoke.Sync;

namespace Smoke.Web.Controllers;

public sealed record WorkspaceNameRequest(string? Name);

/// <summary>A workspace named by its local id, its GitHub id, or both. A row with no local id exists only on GitHub.</summary>
public sealed record WorkspaceRequest(string? Id, string? RemoteId, string? Name);

/// <summary>Items to copy (or move) out of one local workspace into the one in use.</summary>
public sealed record WorkspaceTransferRequest(string? From, List<string>? Keys, bool Move);

/// <summary>One item to copy (or move) out of the workspace in use into another one.</summary>
public sealed record ItemTransferRequest(string? Kind, string? Id, string? To, bool Move);

/// <summary>
/// Data workspaces: one list for this PC and, when connected, the GitHub account. A workspace is a local set of Smoke
/// data and, when linked, the same workspace in the GitHub repository. Switching restarts Smoke.
/// </summary>
[ApiController]
public class WorkspacesController : ControllerBase
{
    private readonly DataSync _sync;
    private readonly NotesStore _notes;
    private readonly ShortcutStore _shortcuts;

    public WorkspacesController(DataSync sync, NotesStore notes, ShortcutStore shortcuts)
    {
        _sync = sync;
        _notes = notes;
        _shortcuts = shortcuts;
    }

    [HttpGet("/api/workspaces")]
    public async Task<IActionResult> List() => Ok(await StateAsync());

    /// <summary>Creates a workspace. Connected to GitHub, it is created there too. It is not switched to.</summary>
    [HttpPost("/api/workspaces")]
    public Task<IActionResult> Create([FromBody] WorkspaceNameRequest r) =>
        Run(async () =>
        {
            if (DataSync.LoadConfig().Owner is null) DataWorkspaces.Create(r.Name ?? string.Empty);
            else await _sync.CreateAsync(r.Name ?? string.Empty);
        });

    /// <summary>Switches to a workspace. A GitHub workspace that is not on this PC yet is loaded first. Restarts Smoke.</summary>
    [HttpPost("/api/workspaces/use")]
    public Task<IActionResult> Use([FromBody] WorkspaceRequest r) =>
        RunThenRestart(async () =>
        {
            if (r.Id is not null) DataWorkspaces.SetActive(r.Id);
            else await _sync.LoadAsync(r.RemoteId ?? string.Empty);
        });

    [HttpPost("/api/workspaces/rename")]
    public Task<IActionResult> Rename([FromBody] WorkspaceRequest r) =>
        Run(async () =>
        {
            if (r.RemoteId is not null) await _sync.RenameAsync(r.RemoteId, r.Name ?? string.Empty);
            else DataWorkspaces.Rename(r.Id ?? string.Empty, r.Name ?? string.Empty);
        });

    /// <summary>Deletes a workspace from GitHub and this PC when it is linked, otherwise only from this PC.</summary>
    [HttpPost("/api/workspaces/delete")]
    public Task<IActionResult> Delete([FromBody] WorkspaceRequest r) =>
        Run(async () =>
        {
            if (r.RemoteId is not null) await _sync.DeleteAsync(r.RemoteId);
            // A GitHub delete removes a linked local workspace itself, except Default, whose data stays until deleted here.
            if (r.RemoteId is null || r.Id == DataWorkspaces.DefaultId) DataWorkspaces.Delete(r.Id ?? string.Empty);
        });

    /// <summary>
    /// Connects a local workspace that is not on GitHub: to the GitHub workspace named by RemoteId (its data merges with
    /// it), or to a new GitHub workspace called Name when RemoteId is empty.
    /// </summary>
    [HttpPost("/api/workspaces/link")]
    public Task<IActionResult> Link([FromBody] WorkspaceRequest r) =>
        Run(() => _sync.LinkAsync(r.Id ?? string.Empty, r.RemoteId, r.Name));

    /// <summary>What can travel from another workspace into the one in use, with what Smoke calls each item.</summary>
    [HttpGet("/api/workspaces/transfer")]
    public IActionResult TransferItems([FromQuery] string from)
    {
        try
        {
            return Ok(new { items = WorkspaceTransfer.Items(from) });
        }
        catch (Exception ex) when (IsKnown(ex)) { return Failure(ex); }
    }

    /// <summary>Copies or moves the chosen items into the workspace in use, then restarts Smoke so its pages read them.</summary>
    [HttpPost("/api/workspaces/transfer")]
    public Task<IActionResult> Transfer([FromBody] WorkspaceTransferRequest r) =>
        RunThenRestart(() =>
        {
            if (string.IsNullOrEmpty(r.From) || r.From == DataWorkspaces.ActiveId)
                throw new InvalidOperationException("Choose a workspace to copy from, other than the one in use.");
            WorkspaceTransfer.Transfer(r.From, r.Keys ?? new List<string>(), r.Move);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Copies or moves one item out of the workspace in use into another workspace on this PC. The workspace in use does
    /// not change, so this does not restart Smoke; a move leaves the item in this workspace's trash, like a delete.
    /// </summary>
    [HttpPost("/api/workspaces/transfer-item")]
    public IActionResult TransferItem([FromBody] ItemTransferRequest r)
    {
        try
        {
            var kind = ItemTransfer.Transfer(r.Kind ?? string.Empty, r.Id ?? string.Empty, r.To ?? string.Empty, r.Move, _notes, _shortcuts);
            // removedHere says whether the item is already gone from this workspace. A plain stored list is not:
            // its page holds the list, so it takes the row out itself after the copy lands.
            return Ok(new { kind = kind.Id, id = r.Id, to = r.To, moved = r.Move, removedHere = !r.Move || kind.ThroughStore, label = kind.Label });
        }
        catch (Exception ex) when (IsKnown(ex)) { return Failure(ex); }
    }

    /// <summary>Every local workspace, then the GitHub workspaces this PC has no local copy of.</summary>
    private async Task<object> StateAsync()
    {
        var config = DataSync.LoadConfig();
        var connected = !string.IsNullOrEmpty(config.Owner);
        var remote = new List<RemoteWorkspace>();
        string? githubError = null;
        if (connected)
        {
            try { remote = await _sync.ListWorkspacesAsync(); }
            catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or JsonException or TaskCanceledException)
            {
                githubError = ex.Message;
            }
        }

        var local = DataWorkspaces.All();
        var onGitHub = remote.Select(r => r.Id).ToHashSet();
        var rows = new List<object>();
        foreach (var w in local)
        {
            var linked = w.RemoteId is not null && onGitHub.Contains(w.RemoteId);
            rows.Add(new
            {
                id = w.Id,
                remoteId = linked ? w.RemoteId : null,
                name = w.Name,
                isDefault = w.Id == DataWorkspaces.DefaultId,
                active = w.Id == DataWorkspaces.ActiveId,
                local = true,
                github = linked,
            });
        }
        var linkedIds = local.Where(w => w.RemoteId is not null).Select(w => w.RemoteId).ToHashSet();
        foreach (var r in remote.Where(r => !linkedIds.Contains(r.Id)))
        {
            rows.Add(new { id = (string?)null, remoteId = r.Id, name = r.Name, active = false, local = false, github = true });
        }

        return new
        {
            active = DataWorkspaces.ActiveId,
            activeName = DataWorkspaces.ActiveName,
            connected,
            login = config.Owner,
            githubError,
            items = rows,
        };
    }

    private async Task<IActionResult> Run(Func<Task> action)
    {
        try
        {
            await action();
            return Ok(await StateAsync());
        }
        catch (Exception ex) when (IsKnown(ex)) { return Failure(ex); }
    }

    /// <summary>Runs the action, then restarts Smoke so every store opens the chosen workspace's data.</summary>
    private async Task<IActionResult> RunThenRestart(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (IsKnown(ex)) { return Failure(ex); }
        App.RestartSmoke();
        return Ok(new { restarting = true });
    }

    private static bool IsKnown(Exception ex) =>
        ex is ArgumentException or InvalidOperationException or HttpRequestException or JsonException or TaskCanceledException;

    private IActionResult Failure(Exception ex) => ex switch
    {
        TaskCanceledException => StatusCode(502, Error("GitHub did not answer in time. Try again.")),
        JsonException => StatusCode(502, Error("GitHub returned data Smoke cannot read: " + ex.Message)),
        HttpRequestException => StatusCode(502, Error(ex.Message)),
        _ => BadRequest(Error(ex.Message)),
    };

    private static object Error(string message) => new { error = new { message } };
}
