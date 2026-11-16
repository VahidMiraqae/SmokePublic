using System.Net.Http;
using System.Diagnostics;
using System.Text;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

public sealed record HttpSendRequest(string? Method, string? Url, Dictionary<string, string>? Headers, string? Body);

/// <summary>Sends a user-composed HTTP request for the HTTP client page (avoids browser CORS limits).</summary>
[ApiController]
public class HttpClientController : ControllerBase
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = true })
    {
        Timeout = TimeSpan.FromSeconds(60)
    };

    private const int MaxBody = 2 * 1024 * 1024;

    [HttpPost("/api/http/send")]
    public async Task<IActionResult> Send([FromBody] HttpSendRequest r)
    {
        try
        {
            r = new HttpSendRequest(r.Method, AShort.Data.VaultStore.Expand(r.Url),
                r.Headers?.ToDictionary(h => h.Key, h => AShort.Data.VaultStore.Expand(h.Value)),
                AShort.Data.VaultStore.Expand(r.Body));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }

        if (!Uri.TryCreate(r.Url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            return BadRequest(new { error = new { message = "Enter a full http(s) URL." } });

        var method = new HttpMethod((r.Method ?? "GET").ToUpperInvariant());
        using var req = new HttpRequestMessage(method, uri);
        if (!string.IsNullOrEmpty(r.Body) && method != HttpMethod.Get && method != HttpMethod.Head)
            req.Content = new StringContent(r.Body, Encoding.UTF8);

        foreach (var (k, v) in r.Headers ?? new())
        {
            if (string.IsNullOrWhiteSpace(k)) continue;
            if (!req.Headers.TryAddWithoutValidation(k.Trim(), v))
            {
                req.Content ??= new StringContent(string.Empty);
                req.Content.Headers.Remove(k.Trim());
                req.Content.Headers.TryAddWithoutValidation(k.Trim(), v);
            }
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using var resp = await Client.SendAsync(req, HttpCompletionOption.ResponseContentRead);
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            sw.Stop();
            var truncated = bytes.Length > MaxBody;
            var text = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, MaxBody));
            var headers = resp.Headers.Concat(resp.Content.Headers)
                .Select(h => new { name = h.Key, value = string.Join(", ", h.Value) });
            return Ok(new
            {
                status = (int)resp.StatusCode,
                reason = resp.ReasonPhrase,
                ms = sw.ElapsedMilliseconds,
                size = bytes.Length,
                truncated,
                headers,
                body = text
            });
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }
    }
}
