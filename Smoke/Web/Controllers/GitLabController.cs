using Smoke.Services;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

/// <summary>GitLab section: open merge requests, assigned to the token's user and all open ones. The token comes from the Vault entry named "GitLab".</summary>
[ApiController]
public class GitLabController : ControllerBase
{
    [HttpGet("/api/gitlab/merge-requests")]
    public async Task<IActionResult> MergeRequests()
    {
        try
        {
            var r = await GitLabClient.FetchAsync();
            return Ok(new { assigned = r.Assigned, assignedTotal = r.AssignedTotal, open = r.Open, openTotal = r.OpenTotal });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }
        catch (Exception ex)
        {
            return StatusCode(502, new { error = new { message = $"Could not reach GitLab: {ex.Message}" } });
        }
    }
}
