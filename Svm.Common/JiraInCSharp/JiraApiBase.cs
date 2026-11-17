using Svm.Common.JiraInCSharp.ApiReqRes;

namespace Svm.Common.JiraInCSharp;

public class JiraApiBase<TRequest, TResponse>
    where TResponse : JiranResponseBase
{
    public required HttpMethod Method { get; init; }
    public required string Address { get; init; }
}
