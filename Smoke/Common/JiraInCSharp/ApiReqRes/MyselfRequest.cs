using System.Text.Json.Serialization;

namespace Smoke.Common.JiraInCSharp.ApiReqRes;

public class MyselfRequest
{
    [Expand("groups")]
    [JsonIgnore]
    public bool ExpandGroups { get; set; }
    [Expand("applicationRoles")]
    [JsonIgnore]
    public bool ExpandApplicationRoles { get; set; }
}
