namespace Smoke.Common.JiraInCSharp.ApiReqRes;

public class SearchRequest
{
    public string? Jql { get; set; }
    public string[]? Fields { get; set; }
    public int MaxResults { get; set; }
    public int StartAt { get; set; }
}
