namespace Smoke.Common.JiraInCSharp.ApiReqRes;

/// <summary>Response of POST /rest/api/2/issue/{key}/worklog -- only the fields this app reads.</summary>
public class WorklogResponse : JiraResponseBase
{
    public string Id { get; set; } = string.Empty;
    public string IssueId { get; set; } = string.Empty;
    public int TimeSpentSeconds { get; set; }
}
