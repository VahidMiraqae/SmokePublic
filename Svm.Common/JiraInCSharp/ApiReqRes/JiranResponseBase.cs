using System.Net;

namespace Svm.Common.JiraInCSharp.ApiReqRes;

public class JiranResponseBase
{
    public HttpStatusCode HttpStatusCode { get; set; }
    public bool IsOk => HttpStatusCode is HttpStatusCode.OK;
}
