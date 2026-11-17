using System.Threading.Tasks;
using AShort.Jira.Core;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public class JiraLoginRequest
{
    public string Host { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public class JiraJqlRequest
{
    public string Jql { get; set; } = string.Empty;

    /// <summary>Name of the saved query this JQL came from, if the user picked one.</summary>
    public string? SavedQueryName { get; set; }
}

public class JiraSaveQueryRequest
{
    public string Name { get; set; } = string.Empty;
    public string Jql { get; set; } = string.Empty;
}

public class JiraDeleteQueryRequest
{
    public string Name { get; set; } = string.Empty;
}

public class JiraColumnRequest
{
    public string Key { get; set; } = string.Empty;
    public bool Visible { get; set; }
}

public class JiraColumnPresetRequest
{
    /// <summary>"all", "default" or "compact".</summary>
    public string Preset { get; set; } = string.Empty;
}

public class JiraColumnViewRequest
{
    public string Key { get; set; } = string.Empty;
    public int View { get; set; }
}

public class JiraColorRequest
{
    /// <summary>"status" or "priority".</summary>
    public string Kind { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    /// <summary>Hex colour, e.g. #2563eb.</summary>
    public string Color { get; set; } = string.Empty;
}

public class JiraTimerRequest
{
    public string TaskId { get; set; } = string.Empty;
}

public class JiraCorrectTimeRequest
{
    public string TaskId { get; set; } = string.Empty;
    /// <summary>Corrected total for today, in seconds.</summary>
    public int Seconds { get; set; }
}

public class JiraLogTimeRequest
{
    public string TaskId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    /// <summary>Optional: log fewer whole minutes than are pending. Null logs all pending.</summary>
    public int? Minutes { get; set; }
}

public class JiraPastTimeRequest
{
    /// <summary>Local date "yyyy-MM-dd" of a finished day.</summary>
    public string Date { get; set; } = string.Empty;
    public string TaskId { get; set; } = string.Empty;
    /// <summary>Corrected total for that day, in seconds; 0 removes the entry.</summary>
    public int Seconds { get; set; }
}

public class JiraPinRequest
{
    public string TaskId { get; set; } = string.Empty;
    /// <summary>True pins the ticket to the bottom, false unpins it.</summary>
    public bool Pinned { get; set; }
}

[ApiController]
public class JiraController : ControllerBase
{
    private readonly JiraManager _jira;

    public JiraController(JiraManager jira) => _jira = jira;

    [HttpGet("/api/jira/state")]
    public IActionResult GetState() => Ok(_jira.GetState());

    [HttpPost("/api/jira/login")]
    public async Task<IActionResult> Login([FromBody] JiraLoginRequest request)
    {
        var ok = await _jira.LoginAsync(request.Host, request.Username, request.Password);
        if (!ok)
            return Unauthorized(new { error = new { code = "ERR_JIRA_LOGIN", message = "Jira login failed. Check the host, username, and password." } });

        return Ok(_jira.GetState());
    }

    [HttpPost("/api/jira/logout")]
    public IActionResult Logout()
    {
        _jira.Logout();
        return Ok(_jira.GetState());
    }

    [HttpPut("/api/jira/jql")]
    public async Task<IActionResult> SetJql([FromBody] JiraJqlRequest request)
    {
        // The query is saved only once Jira accepts it; otherwise report why and keep the old one.
        var error = await _jira.SetJqlAsync(request.Jql, request.SavedQueryName);
        if (error == AShort.Jira.Core.JiraManager.BusyMessage)
            return Conflict(new { error = new { code = "ERR_JIRA_BUSY", message = error } });
        if (error is not null)
            return BadRequest(new { error = new { code = "ERR_JIRA_JQL", message = error } });

        return Ok(_jira.GetState());
    }

    [HttpPost("/api/jira/refresh")]
    public async Task<IActionResult> Refresh()
    {
        await _jira.RefreshAsync();
        return Ok(_jira.GetState());
    }

    [HttpPost("/api/jira/queries")]
    public IActionResult SaveQuery([FromBody] JiraSaveQueryRequest request)
    {
        _jira.SaveQuery(request.Name, request.Jql);
        return Ok(_jira.GetState());
    }

    [HttpPost("/api/jira/queries/delete")]
    public IActionResult DeleteQuery([FromBody] JiraDeleteQueryRequest request)
    {
        _jira.DeleteQuery(request.Name);
        return Ok(_jira.GetState());
    }

    [HttpPut("/api/jira/pin")]
    public IActionResult SetPinned([FromBody] JiraPinRequest request)
    {
        if (!_jira.SetPinned(request.TaskId, request.Pinned))
            return BadRequest(new { error = new { code = "ERR_JIRA_PIN", message = "A task id is required." } });

        return Ok(_jira.GetState());
    }

    [HttpPut("/api/jira/columns")]
    public async Task<IActionResult> SetColumn([FromBody] JiraColumnRequest request)
    {
        _jira.SetColumnVisible(request.Key, request.Visible);

        // BuildFieldList only requests enabled custom fields, so a column that was
        // hidden has no data yet. Refetch so it renders immediately instead of
        // staying blank until the next focus refresh.
        if (request.Visible)
            await _jira.RefreshAsync();

        return Ok(_jira.GetState());
    }

    [HttpPut("/api/jira/columns/preset")]
    public async Task<IActionResult> SetColumnPreset([FromBody] JiraColumnPresetRequest request)
    {
        if (!_jira.ApplyColumnPreset(request.Preset))
            return BadRequest(new { error = new { code = "ERR_JIRA_PRESET", message = "Unknown column preset." } });

        // Newly shown columns need their data; the field list depends on what is visible.
        await _jira.RefreshAsync(null, waitForRunning: true);
        return Ok(_jira.GetState());
    }

    /// <summary>Proxies a Jira avatar image. The browser cannot authenticate against
    /// the Jira host, so the request is made server-side with the stored credentials.</summary>
    [HttpGet("/api/jira/avatar")]
    public async Task<IActionResult> Avatar([FromQuery] string url)
    {
        var (bytes, contentType) = await _jira.GetAvatarAsync(url ?? string.Empty);
        if (bytes.Length == 0 || string.IsNullOrEmpty(contentType)) return NotFound();

        return File(bytes, contentType);
    }

    [HttpPut("/api/jira/column-view")]
    public IActionResult SetColumnView([FromBody] JiraColumnViewRequest request)
    {
        _jira.SetColumnView(request.Key, request.View);
        return Ok(_jira.GetState());
    }

    [HttpPut("/api/jira/colors")]
    public IActionResult SetColor([FromBody] JiraColorRequest request)
    {
        if (!_jira.SetColor(request.Kind, request.Name, request.Color))
            return BadRequest(new { error = new { code = "ERR_JIRA_COLOR", message = "Invalid colour request." } });

        return Ok(_jira.GetState());
    }

    [HttpPost("/api/jira/timer/toggle")]
    public IActionResult ToggleTimer([FromBody] JiraTimerRequest request)
    {
        _jira.ToggleTimer(request.TaskId);
        return Ok(_jira.GetState());
    }

    [HttpPost("/api/jira/timer/correct")]
    public IActionResult CorrectTime([FromBody] JiraCorrectTimeRequest request)
    {
        if (!_jira.CorrectTime(request.TaskId, request.Seconds))
            return BadRequest(new { error = new { code = "ERR_JIRA_CORRECT_TIME", message = "Invalid time correction." } });

        return Ok(_jira.GetState());
    }

    [HttpPost("/api/jira/timer/correct-day")]
    public IActionResult CorrectDay([FromBody] JiraPastTimeRequest request)
    {
        if (!_jira.CorrectPastTime(request.Date, request.TaskId, request.Seconds))
            return BadRequest(new { error = new { code = "ERR_JIRA_DAY", message = "That day or task is not available for correction." } });

        return Ok(_jira.GetState());
    }

    [HttpPost("/api/jira/logtime")]
    public async Task<IActionResult> LogTime([FromBody] JiraLogTimeRequest request)
    {
        var (ok, message) = await _jira.LogTimeAsync(request.TaskId, request.Description, request.Minutes);
        if (!ok)
            return BadRequest(new { error = new { code = "ERR_JIRA_LOGTIME", message } });

        return Ok(new { message, state = _jira.GetState() });
    }
}
