using System.Net;

namespace Svm.Common.JiraInCSharp.ApiReqRes;

public class JiranResponseBase
{
    public HttpStatusCode HttpStatusCode { get; set; }
    // Any 2xx is success. Jira answers 201 Created for POSTs such as the
    // worklog endpoint, so comparing against 200 alone reported successful
    // writes as rejections ("Jira rejected the worklog (201)").
    public bool IsOk => (int)HttpStatusCode is >= 200 and < 300;
}
