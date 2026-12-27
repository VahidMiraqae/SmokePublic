namespace Smoke.Common.JiraInCSharp.ApiReqRes;

[AttributeUsage(AttributeTargets.Property)]
public class ExpandAttribute(string value) : Attribute
{
    public string Value { get; set; } = value;
}