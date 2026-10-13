using Svm.Common.JiraInCSharp.ApiReqRes;

namespace Svm.Common.JiraInCSharp;

public class JiraApiBase<TRequest, TResponse>
    where TResponse : JiranResponseBase
{
    public HttpMethod Method { get; init; }
    public string Address { get; init; }
}
