using Svm.Common.JiraInCSharp.ApiObjects;

namespace Svm.Common.JiraInCSharp.ApiReqRes;

public class SearchResponse : JiranResponseBase
{
    public string? Expand { get; set; }
    public int StartAt { get; set; }
    public int MaxResults { get; set; }
    public int Total { get; set; }
    public JiraIssue[]? Issues { get; set; }
}
