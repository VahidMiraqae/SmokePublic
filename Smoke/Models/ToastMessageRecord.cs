namespace Smoke.Models;

public class ToastMessageRecord
{
    public string MessageId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    /// <summary>The web page in the Smoke UI that the toast opens, such as "/messages".</summary>
    public string Route { get; set; } = "/";
}
