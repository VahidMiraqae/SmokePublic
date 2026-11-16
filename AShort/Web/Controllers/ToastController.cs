using AShort.Services;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public class ToastRequest
{
    public string Title { get; set; } = "AShort";
    public string Body { get; set; } = string.Empty;
}

[ApiController]
public class ToastController : ControllerBase
{
    // Path-compatible with the Automation Manager's toast delivery target.
    [HttpPost("/toast")]
    public IActionResult Post([FromBody] ToastRequest request)
    {
        const int MaxTitle = 200, MaxBody = 100_000;
        var title = string.IsNullOrWhiteSpace(request.Title) ? "AShort" : request.Title;
        if (title.Length > MaxTitle) title = title[..MaxTitle];
        var body = request.Body ?? string.Empty;
        if (body.Length > MaxBody) body = body[..MaxBody];
        var messageId = ToastStore.Save(title, body);
        AShort.Data.NotificationLog.Add(title, body);
        ToastService.Show(title, body, messageId);
        return Ok(new { ok = true, messageId });
    }

    [HttpGet("/api/toast/messages/{messageId}")]
    public IActionResult GetMessage(string messageId)
    {
        var record = ToastStore.Load(messageId);
        return record is null ? NotFound() : Ok(record);
    }
}
