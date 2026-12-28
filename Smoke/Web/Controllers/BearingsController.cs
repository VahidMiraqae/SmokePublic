using Microsoft.AspNetCore.Mvc;
using Smoke.Bearings;

namespace Smoke.Web.Controllers;

public sealed record KeepBearingRequest(string? Id, string? Note);

/// <summary>The Bearings page: the local catalogue, recommendations from it, and the shortlist.</summary>
[ApiController]
[Route("/api/bearings")]
public sealed class BearingsController(BearingStore shortlist) : ControllerBase
{
    [HttpGet]
    public IActionResult List([FromQuery] BearingNeeds needs) => Ok(new
    {
        items = BearingMatcher.Filter(BearingCatalog.All, needs),
        notes = BearingMatcher.Notes(BearingCatalog.All, needs),
    });

    [HttpPost("recommend")]
    public IActionResult Recommend([FromBody] BearingNeeds needs) => Ok(new
    {
        items = BearingMatcher.Recommend(BearingCatalog.All, needs),
        notes = BearingMatcher.Notes(BearingCatalog.All, needs),
    });

    [HttpGet("shortlist")]
    public IActionResult Shortlist() => Ok(new { items = shortlist.All() });

    [HttpPost("shortlist")]
    public IActionResult Keep([FromBody] KeepBearingRequest request) =>
        shortlist.Keep(request.Id, request.Note) is { } item
            ? Ok(new { item })
            : BadRequest(new { error = new { message = "That bearing is not in the catalogue." } });

    [HttpDelete("shortlist/{id}")]
    public IActionResult Remove(string id)
    {
        shortlist.Remove(id);
        return Ok(new { id });
    }
}
