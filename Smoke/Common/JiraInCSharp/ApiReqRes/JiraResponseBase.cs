using System.Net;

namespace Smoke.Common.JiraInCSharp.ApiReqRes;

public class JiraResponseBase
{
    public HttpStatusCode HttpStatusCode { get; set; }
    // Any 2xx is success. Jira answers 201 Created for POSTs such as the
    // worklog endpoint, so comparing against 200 alone reported successful
    // writes as rejections ("Jira rejected the worklog (201)").
    // Jira reports a rejected request (bad JQL, missing permission) as
    // { "errorMessages": [...], "errors": { field: text } } with a 4xx status.
    public string[]? ErrorMessages { get; set; }
    public Dictionary<string, string>? Errors { get; set; }
    // Set by the caller when the body was not JSON (proxy page, gateway error).
    public string? RawError { get; set; }

    /// <summary>Jira's own explanation of a failure, or a status-based fallback.</summary>
    public string ErrorText()
    {
        var parts = new List<string>();
        if (ErrorMessages is not null) parts.AddRange(ErrorMessages.Where(m => !string.IsNullOrWhiteSpace(m)));
        if (Errors is not null) parts.AddRange(Errors.Values.Where(m => !string.IsNullOrWhiteSpace(m)));
        if (parts.Count > 0) return string.Join(" ", parts);
        if (!string.IsNullOrWhiteSpace(RawError)) return RawError!;
        return $"Jira answered {(int)HttpStatusCode} {HttpStatusCode}.";
    }

    // True when a 2xx body was not valid JSON (SSO or portal page): not a success.
    public bool ParseFailed { get; set; }

    public bool IsOk => !ParseFailed && (int)HttpStatusCode is >= 200 and < 300;
}
