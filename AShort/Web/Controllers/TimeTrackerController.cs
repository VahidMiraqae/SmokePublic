using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using AShort.Data;
using Microsoft.AspNetCore.Mvc;

namespace AShort.Web.Controllers;

/// <summary>Read-only view of the Time Tracker site. Logs in with the vault entry named "Time Tracker".</summary>
[ApiController]
public class TimeTrackerController : ControllerBase
{
    private const string Base = "https://timetracker.npgnasr.com";
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static (DateTime At, JsonElement Snap)? _cache;

    // One client for all requests. The cookie jar is shared, so each login clears the site's cookies first (see Status).
    private static readonly CookieContainer Cookies = new();
    private static readonly HttpClient Http = new(new HttpClientHandler { CookieContainer = Cookies, AllowAutoRedirect = true })
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    [HttpGet("/api/timetracker/status")]
    public async Task<IActionResult> Status()
    {
        await Gate.WaitAsync();
        try
        {
            if (_cache is { } c && DateTime.UtcNow - c.At < TimeSpan.FromSeconds(10))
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
}
