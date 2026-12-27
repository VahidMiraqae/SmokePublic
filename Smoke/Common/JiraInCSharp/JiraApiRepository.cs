using System.Net.Http;
using Smoke.Common.JiraInCSharp.ApiReqRes;

namespace Smoke.Common.JiraInCSharp;

public class JiraApiRepository
{
    public JiraApiBase<MyselfRequest, MyselfResponse> MySelf { get; } = new JiraApiBase<MyselfRequest, MyselfResponse>() { Address = "myself", Method = HttpMethod.Get };
    public JiraApiBase<SearchRequest, SearchResponse> Search { get; } = new JiraApiBase<SearchRequest, SearchResponse>() { Address = "search", Method = HttpMethod.Post };
}
