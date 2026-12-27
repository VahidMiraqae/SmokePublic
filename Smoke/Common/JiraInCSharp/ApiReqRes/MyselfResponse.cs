using Smoke.Common.JiraInCSharp.ApiObjects;

namespace Smoke.Common.JiraInCSharp.ApiReqRes;

public class MyselfResponse : JiraResponseBase
{
    public string? Self { get; set; }
    public string? Key { get; set; }
    public string? Name { get; set; }
    public Dictionary<string, string>? AvatarUrls { get; set; }
    public string? DisplayName { get; set; }
    public bool Active { get; set; }
    public bool Deleted { get; set; }
    public string? TimeZone { get; set; }
    public string? Locale { get; set; }
    public Groups? Groups { get; set; }
    public ApplicationRoles? ApplicationRoles { get; set; }
    public string? Expand { get; set; }
}
