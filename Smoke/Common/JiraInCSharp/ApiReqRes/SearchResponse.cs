using Smoke.Common.JiraInCSharp.ApiObjects;

namespace Smoke.Common.JiraInCSharp.ApiReqRes;

public class SearchResponse : JiraResponseBase
{
    public string? Expand { get; set; }
    public int StartAt { get; set; }
    public int MaxResults { get; set; }
    public int Total { get; set; }
    public JiraIssue[]? Issues { get; set; }
}
