using AShort.Smtp.Core;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

/// <summary>
/// SMTP diagnostics: run a full SMTP conversation (DNS, connect, TLS, EHLO,
/// AUTH, MAIL/RCPT/DATA) against any server and return every step with the
/// raw replies, so the web UI can show exactly what worked and what failed.
/// </summary>
[ApiController]
public class SmtpController : ControllerBase
{
    [HttpPost("/api/smtp/test")]
    public async Task<IActionResult> Test([FromBody] SmtpTestRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Host))
        {
            return BadRequest(new { error = new { message = "Host is required." } });
        }

        try
        {
            var result = await SmtpTester.RunAsync(request);
            return Ok(result);
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }
    }
}
