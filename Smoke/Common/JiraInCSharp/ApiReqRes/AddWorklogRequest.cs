namespace Smoke.Common.JiraInCSharp.ApiReqRes;

/// <summary>
/// Body for POST /rest/api/2/issue/{key}/worklog. Started is a string in the
/// Jira-required "yyyy-MM-ddTHH:mm:ss.fff+0000" form (built by JiraApiCaller),
/// so no date converter is involved.
/// </summary>
public class AddWorklogRequest
{
    public string? Comment { get; set; }
    public string Started { get; set; } = string.Empty;
    public int TimeSpentSeconds { get; set; }
}
