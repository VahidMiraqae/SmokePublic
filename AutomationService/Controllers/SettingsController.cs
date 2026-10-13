using AutomationService.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AutomationService.Controllers;

/// <summary>
/// Key-value settings stored in the database. Used for port, shutdown timeout, notification defaults, log retention, etc.
/// GET returns all settings as a flat object. PUT replaces all settings.
/// </summary>
[ApiController]
[Route("api/v1/[controller]")]
public class SettingsController : ControllerBase
{
    private readonly AutomationDbContext _db;

    /// <summary>
    /// Initializes the settings controller.
    /// </summary>
    public SettingsController(AutomationDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Returns all settings as a flat key-value dictionary.
    /// </summary>
    [HttpGet]
    public IActionResult GetAll()
    {
        var settings = _db.Settings.ToDictionary(s => s.Key, s => s.Value);
        return Ok(settings);
    }

    /// <summary>
    /// Replaces all settings. The entire body becomes the new settings object. Any keys not in the body are removed.
    /// </summary>
    /// <param name="settings">Flat key-value dictionary of settings to store.</param>
    [HttpPut]
    public IActionResult Update([FromBody] Dictionary<string, string?> settings)
    {
        var existing = _db.Settings.ToList();
        _db.Settings.RemoveRange(existing);
        _db.SaveChanges();

        foreach (var kv in settings)
        {
            _db.Settings.Add(new SettingEntity { Key = kv.Key, Value = kv.Value });
        }
        _db.SaveChanges();
        return Ok(settings);
    }
}
