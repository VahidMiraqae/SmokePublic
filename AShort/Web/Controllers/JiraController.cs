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

public class JiraTimerRequest
{
    public string TaskId { get; set; } = string.Empty;
}

public class JiraLogTimeRequest
{
    public string TaskId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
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
        _jira.JqlSearch = request.Jql;
        await _jira.RefreshAsync();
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

    [HttpPut("/api/jira/columns")]
    public IActionResult SetColumn([FromBody] JiraColumnRequest request)
    {
        _jira.SetColumnVisible(request.Key, request.Visible);
        return Ok(_jira.GetState());
    }

    [HttpPost("/api/jira/timer/toggle")]
    public IActionResult ToggleTimer([FromBody] JiraTimerRequest request)
    {
        _jira.ToggleTimer(request.TaskId);
        return Ok(_jira.GetState());
    }

    [HttpPost("/api/jira/logtime")]
    public async Task<IActionResult> LogTime([FromBody] JiraLogTimeRequest request)
    {
        var (ok, message) = await _jira.LogTimeAsync(request.TaskId, request.Description);
        if (!ok)
            return BadRequest(new { error = new { code = "ERR_JIRA_LOGTIME", message } });

        return Ok(new { message, state = _jira.GetState() });
    }
}
