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
        var title = string.IsNullOrWhiteSpace(request.Title) ? "AShort" : request.Title;
        var messageId = ToastStore.Save(title, request.Body);
        ToastService.Show(title, request.Body, messageId);
        return Ok(new { ok = true, messageId });
    }

    [HttpGet("/api/toast/messages/{messageId}")]
    public IActionResult GetMessage(string messageId)
    {
        var record = ToastStore.Load(messageId);
        return record is null ? NotFound() : Ok(record);
    }
}
