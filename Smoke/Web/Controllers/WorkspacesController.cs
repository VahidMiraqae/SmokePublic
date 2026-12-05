using Microsoft.AspNetCore.Mvc;
using Smoke.Data;

namespace Smoke.Web.Controllers;

public sealed record WorkspaceNameRequest(string? Name);

/// <summary>Data workspaces: separate sets of Smoke data (for example Home and Work). Switching restarts Smoke.</summary>
[ApiController]
public class WorkspacesController : ControllerBase
{
    [HttpGet("/api/workspaces")]
    public IActionResult List() => Ok(State());

    [HttpPost("/api/workspaces")]
    public IActionResult Create([FromBody] WorkspaceNameRequest r) =>
        Run(() => DataWorkspaces.Create(r.Name ?? string.Empty));

    [HttpPut("/api/workspaces/{id}")]
    public IActionResult Rename(string id, [FromBody] WorkspaceNameRequest r) =>
        Run(() => DataWorkspaces.Rename(id, r.Name ?? string.Empty));

    [HttpDelete("/api/workspaces/{id}")]
    public IActionResult Delete(string id) =>
        Run(() => DataWorkspaces.Delete(id));

    /// <summary>Saves the choice, then restarts Smoke so every store opens the new workspace's data.</summary>
    [HttpPost("/api/workspaces/{id}/activate")]
    public IActionResult Activate(string id)
    {
        try
        {
            DataWorkspaces.SetActive(id);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }
        App.RestartSmoke();
        return Ok(State());
    }

    private IActionResult Run(Action action)
    {
        try
        {
            action();
            return Ok(State());
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }
    }

    private static object State() => new
    {
        active = DataWorkspaces.ActiveId,
        activeName = DataWorkspaces.ActiveName,
        items = DataWorkspaces.All().Select(w => new { id = w.Id, name = w.Name, repo = DataWorkspaces.SyncRepoName(w.Id, w.Name) }),
    };
}
