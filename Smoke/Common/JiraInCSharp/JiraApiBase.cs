using System.Net.Http;
using Smoke.Common.JiraInCSharp.ApiReqRes;

namespace Smoke.Common.JiraInCSharp;

public class JiraApiBase<TRequest, TResponse>
    where TResponse : JiraResponseBase
{
    public required HttpMethod Method { get; init; }
    public required string Address { get; init; }
}
