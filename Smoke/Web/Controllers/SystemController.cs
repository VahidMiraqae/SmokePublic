using Smoke.Machine;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

/// <summary>
/// The system report: the hardware of this PC, its drivers and services, and the software installed on it, as the
/// System info page shows it and as the system_info MCP tool hands it to an AI. Read-only - nothing here changes
/// the machine, and the report is deliberately not part of LAN access, so only this PC can ask for it.
/// </summary>
[ApiController]
public class SystemController : ControllerBase
{
    // Walking the device tree takes seconds, so the read runs off the request thread.
    [HttpGet("/api/system")]
    public async Task<IActionResult> Inventory([FromQuery] bool refresh = false)
    {
        try
        {
            return Ok(await Task.Run(() => SystemInventory.Get(refresh)));
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = new { message = ex.Message } });
        }
    }

    /// <summary>The report as the markdown text the page copies and the MCP tool returns.</summary>
    [HttpGet("/api/system/report")]
    public async Task<IActionResult> Report([FromQuery] string? section = null, [FromQuery] bool refresh = false)
    {
        try
        {
            var inventory = await Task.Run(() => SystemInventory.Get(refresh));
            if (section is not null && inventory.Find(section) is null)
                return NotFound(new { error = new { message = $"No section '{section}'. The report has: {SectionIds(inventory)}." } });

            return Ok(new { text = SystemReport.Markdown(inventory, section) });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = new { message = ex.Message } });
        }
    }

    private static string SectionIds(Inventory inventory) => string.Join(", ", inventory.Sections.Select(s => s.Id));
}