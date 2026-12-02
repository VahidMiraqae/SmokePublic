using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Smoke.Data;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

/// <summary>Time Tracker site: reads today's status and runs its start/break/end buttons. Logs in with the vault entry named "Time Tracker".</summary>
[ApiController]
public class TimeTrackerController : ControllerBase
{
    private const string Base = "https://timetracker.npgnasr.com";
    private static readonly string[] Actions = { "StartDay", "StartBreak", "EndBreak", "EndDay" };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static (DateTime At, JsonElement Snap)? _cache;

    // One client for all requests. The cookie jar is shared, so each login clears the site's cookies first (see Run).
    private static readonly CookieContainer Cookies = new();
    private static readonly HttpClient Http = new(new HttpClientHandler { CookieContainer = Cookies, AllowAutoRedirect = true })
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    [HttpGet("/api/timetracker/status")]
    public Task<IActionResult> Status() => Run(null);

    // Same buttons as the site: StartDay, StartBreak, EndBreak, EndDay. Returns the snapshot after the action.
    // The route parameter is not named "action": MVC reserves that name, so the route would never match.
    [HttpPost("/api/timetracker/run/{step}")]
    public Task<IActionResult> Act(string step) =>
        Array.IndexOf(Actions, step) < 0 ? Task.FromResult<IActionResult>(NotFound()) : Run(step);

    private async Task<IActionResult> Run(string? action)
    {
        await Gate.WaitAsync();
        try
        {
            if (action is null && _cache is { } c && DateTime.UtcNow - c.At < TimeSpan.FromSeconds(10))
                return Ok(new { snapshot = c.Snap });

            var cred = VaultStore.RevealByName("Time Tracker");
            if (cred is null || string.IsNullOrEmpty(cred.Value.Secret))
                return BadRequest(new { error = new { message = "Add a Vault entry named 'Time Tracker' with your username and password." } });

            // Expire old site cookies so a stale session cannot send the login page straight to /Time.
            var siteUri = new Uri(Base);
            foreach (Cookie old in Cookies.GetCookies(siteUri).ToList())
                Cookies.Add(new Cookie(old.Name, string.Empty, old.Path, old.Domain) { Expired = true });

            var login = await Http.GetStringAsync($"{Base}/Account/Login");
            var token = Regex.Match(login, "__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = cred.Value.Username ?? string.Empty,
                ["Password"] = cred.Value.Secret!,
                ["RememberMe"] = "false",
                ["ReturnUrl"] = "/Time",
                ["__RequestVerificationToken"] = token
            });
            var page = await (await Http.PostAsync($"{Base}/Account/Login", form)).Content.ReadAsStringAsync();

            if (action is not null)
            {
                var actionToken = Regex.Match(page, "__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{Base}/Time/{action}")
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = actionToken })
                };
                request.Headers.Add("RequestVerificationToken", actionToken);
                using var response = await Http.SendAsync(request);
                var body = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                    return BadRequest(new { error = new { message = SiteError(body) } });

                // The site answers with the new snapshot, in the same shape as the status page.
                if (TryParseSnapshot(body, out var fresh))
                {
                    _cache = (DateTime.UtcNow, fresh);
                    return Ok(new { snapshot = fresh });
                }
                page = await Http.GetStringAsync($"{Base}/Time");
            }

            var m = Regex.Match(page, @"const SNAP = (\{.*?\});");
            if (!m.Success)
                return BadRequest(new { error = new { message = "Could not read the timer state (login failed?)." } });

            var snap = JsonDocument.Parse(m.Groups[1].Value).RootElement.Clone();
            _cache = (DateTime.UtcNow, snap);
            return Ok(new { snapshot = snap });
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = new { message = ex.Message } });
        }
        finally { Gate.Release(); }
    }

    private static bool TryParseSnapshot(string body, out JsonElement snap)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("status", out _))
            {
                snap = doc.RootElement.Clone();
                return true;
            }
        }
        catch (JsonException) { }
        snap = default;
        return false;
    }

    // The site answers failed actions with JSON { "error": "..." }.
    private static string SiteError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String)
                return e.GetString() ?? "Request failed.";
        }
        catch (JsonException) { }
        return "Request failed.";
    }
}
