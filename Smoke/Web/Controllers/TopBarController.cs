using System.Text.RegularExpressions;
using Smoke.Services;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

public class TopBarRequest
{
    public string Text { get; set; } = string.Empty;
    public string? Level { get; set; }
}

public class TopBarOwnerRequest
{
    public string? Name { get; set; }
}

public class TopBarNotifyRequest
{
    public bool Enabled { get; set; }
}

public class TopBarProgressBandRequest
{
    public int UpTo { get; set; }
    public string? Severity { get; set; }
}

/// <summary>Body for PUT /api/topbar/indicators/{key}. Enum fields are names such as "Diamond" or "Blink".</summary>
public class TopBarIndicatorRequest
{
    public string? Shape { get; set; }
    /// <summary>Optional SVG path data on a 24 x 24 grid, drawn instead of Shape.</summary>
    public string? Icon { get; set; }
    /// <summary>Optional 0-100, drawn as a vertical bar beside the icon (for example a download's progress).</summary>
    public int? Progress { get; set; }
    /// <summary>Optional bar colours by progress, for example [{ "upTo": 20, "severity": "Alert" }]. The first band that reaches the progress is used.</summary>
    public List<TopBarProgressBandRequest>? ProgressBands { get; set; }
    /// <summary>Optional icon colour as #RRGGBB. Overrides the severity colour of the icon.</summary>
    public string? Tint { get; set; }
    /// <summary>Optional short text (up to 6 characters) drawn in the indicator colour instead of the icon, for example a number.</summary>
    public string? Value { get; set; }
    public string? Severity { get; set; }
    public string? Motion { get; set; }
    public string Label { get; set; } = string.Empty;
    public string? Detail { get; set; }
    public string? Route { get; set; }
    public int? TtlSeconds { get; set; }
}

/// <summary>
/// Top bar API. Indicators are written by registered apps only: register a name with POST /api/topbar/owners,
/// then send its token in the X-Topbar-Token header. An app can only change keys that start with its own name and a dot.
/// See docs/topbar-api.md.
/// </summary>
[ApiController]
public class TopBarController : ControllerBase
{
    private const string TokenHeader = "X-Topbar-Token";
    private const int MaxTtlSeconds = 7 * 24 * 3600;
    private const int MaxProgressBands = 5;
    private static readonly Regex KeyRule = new(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);
    private static readonly Regex RouteRule = new(@"^/(?![/\\])[^\s\\]*$", RegexOptions.CultureInvariant);
    private static readonly Regex IconRule = new(@"^[MmLlHhVvCcSsQqTtAaZz0-9.,\-\s]{1,1000}$", RegexOptions.CultureInvariant);
    private static readonly Regex TintRule = new(@"^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant);

    // Posts a one-off message to the top bar. Level: info, success, warning or alert. Kept for older callers.
    [HttpPost("/api/topbar")]
    public IActionResult Post([FromBody] TopBarRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            return BadRequest(new { ok = false, error = "Text is required." });
        }

        var severity = (request.Level ?? "info").Trim().ToLowerInvariant() switch
        {
            "success" => TopBarSeverity.Ok,
            "warning" => TopBarSeverity.Warn,
            "alert" => TopBarSeverity.Alert,
            _ => TopBarSeverity.Info
        };
        var item = TopBarStore.AddMessage(request.Text, severity);
        return Ok(new { ok = true, id = item.Key });
    }

    [HttpGet("/api/topbar")]
    public IActionResult Get() => Ok(TopBarStore.Snapshot());

    // Clears the one-off messages only. Indicators are removed by their owners.
    [HttpDelete("/api/topbar")]
    public IActionResult Clear()
    {
        TopBarStore.ClearMessages();
        return Ok(new { ok = true });
    }

    /// <summary>Registers an app name and returns its token. The token is shown once and cannot be recovered.</summary>
    [HttpPost("/api/topbar/owners")]
    public IActionResult Register([FromBody] TopBarOwnerRequest request)
    {
        if (!TopBarOwners.IsValidName(request.Name))
        {
            return BadRequest(new { ok = false, error = "Name must be 2-32 characters: lowercase letters, digits and '-', starting with a letter or digit." });
        }

        var token = TopBarOwners.Register(request.Name!);
        if (token is null)
        {
            return Conflict(new { ok = false, error = "That name is already registered or reserved." });
        }
        return StatusCode(201, new { ok = true, name = request.Name, token });
    }

    // Sets or updates the indicator with this key. Re-sending the same Pulse or Blink restarts its motion.
    [HttpPut("/api/topbar/indicators/{key}")]
    public IActionResult Put(string key, [FromBody] TopBarIndicatorRequest request, [FromHeader(Name = TokenHeader)] string? token)
    {
        var (owner, error) = Authorize(key, token);
        if (error is not null) return error;

        if (string.IsNullOrWhiteSpace(request.Label))
        {
            return BadRequest(new { ok = false, error = "Label is required." });
        }
        if (request.Route is not null && !RouteRule.IsMatch(request.Route))
        {
            return BadRequest(new { ok = false, error = "Route must be a path on Smoke, such as /prayer." });
        }
        if (request.TtlSeconds is < 0 or > MaxTtlSeconds)
        {
            return BadRequest(new { ok = false, error = $"TtlSeconds must be between 0 and {MaxTtlSeconds}." });
        }
        if (!TryParse(request.Shape, TopBarShape.Circle, out var shape) ||
            !TryParse(request.Severity, TopBarSeverity.Info, out var severity) ||
            !TryParse(request.Motion, TopBarMotion.Steady, out var motion))
        {
            return BadRequest(new { ok = false, error = "Unknown shape, severity or motion." });
        }

        if (request.Icon is not null && !IconRule.IsMatch(request.Icon))
        {
            return BadRequest(new { ok = false, error = "Icon must be SVG path data on a 24 x 24 grid." });
        }
        if (request.Progress is < 0 or > 100)
        {
            return BadRequest(new { ok = false, error = "Progress must be between 0 and 100." });
        }
        if (request.Tint is not null && !TintRule.IsMatch(request.Tint))
        {
            return BadRequest(new { ok = false, error = "Tint must be a colour such as #3B82F6." });
        }

        List<TopBarProgressBand>? bands = null;
        if (request.ProgressBands is not null)
        {
            if (request.ProgressBands.Count > MaxProgressBands)
            {
                return BadRequest(new { ok = false, error = $"ProgressBands allows at most {MaxProgressBands} bands." });
            }
            bands = new List<TopBarProgressBand>();
            foreach (var band in request.ProgressBands.OrderBy(b => b.UpTo))
            {
                if (band.UpTo is < 0 or > 100)
                {
                    return BadRequest(new { ok = false, error = "ProgressBands upTo must be between 0 and 100." });
                }
                if (!TryParse(band.Severity, TopBarSeverity.Info, out var bandSeverity))
                {
                    return BadRequest(new { ok = false, error = "Unknown severity in ProgressBands." });
                }
                bands.Add(new TopBarProgressBand(band.UpTo, bandSeverity));
            }
        }

        var label = request.Label.Trim();
        var detail = string.IsNullOrWhiteSpace(request.Detail) ? null : request.Detail.Trim();
        var now = DateTime.Now;
        TopBarStore.Set(new TopBarIndicator(
            Key: key,
            Owner: owner!,
            Shape: shape,
            Severity: severity,
            Motion: motion,
            Label: label.Length > 200 ? label[..200] : label,
            Detail: detail is not null && detail.Length > 500 ? detail[..500] : detail,
            Route: request.Route,
            ExpiresAt: request.TtlSeconds is > 0 ? now.AddSeconds(request.TtlSeconds.Value) : null,
            UpdatedAt: now,
            Icon: request.Icon,
            Progress: request.Progress,
            ProgressBands: bands,
            Tint: request.Tint,
            Value: request.Value?.Trim() is { Length: > 0 } value ? value[..Math.Min(value.Length, 6)] : null));
        return Ok(new { ok = true, key });
    }

    // Records the acknowledgement and stops the motion. Returns the indicator's AckedAt through GET.
    [HttpPost("/api/topbar/indicators/{key}/ack")]
    public IActionResult Acknowledge(string key, [FromHeader(Name = TokenHeader)] string? token)
    {
        var (_, error) = Authorize(key, token);
        if (error is not null) return error;
        return Ok(new { ok = true, found = TopBarStore.Acknowledge(key) });
    }

    [HttpDelete("/api/topbar/indicators/{key}")]
    public IActionResult Remove(string key, [FromHeader(Name = TokenHeader)] string? token)
    {
        var (_, error) = Authorize(key, token);
        if (error is not null) return error;
        return Ok(new { ok = true, removed = TopBarStore.Remove(key) });
    }

    [HttpGet("/api/topbar/indicators")]
    public IActionResult List() => Ok(TopBarStore.Snapshot());

    // Owners (sections) whose indicators are hidden from the top bar, and the single icons the user hid by right-clicking them.
    [HttpGet("/api/topbar/notify")]
    public IActionResult GetNotify() => Ok(new { muted = TopBarStore.MutedOwners(), strip = TopBarStore.StripOwners(), hidden = TopBarStore.HiddenIcons() });

    // Turns one owner's top bar indicators on or off. Enabled = true shows them.
    [HttpPut("/api/topbar/notify/{owner}")]
    public IActionResult SetNotify(string owner, [FromBody] TopBarNotifyRequest request)
    {
        if (!TopBarOwners.IsValidName(owner))
        {
            return BadRequest(new { ok = false, error = "Unknown owner name." });
        }
        TopBarStore.SetMuted(owner, !request.Enabled);
        return Ok(new { ok = true, muted = TopBarStore.MutedOwners() });
    }

    // What the strip inside the Smoke window shows: the owners turned on for it, and their indicators.
    [HttpGet("/api/topbar/strip")]
    public IActionResult GetStrip() => Ok(new
    {
        owners = TopBarStore.StripOwners(),
        // Shape and severity by name: that is what the page draws from, in the dock too.
        items = TopBarStore.StripSnapshot().Select(i => new
        {
            i.Key, i.Label, i.Detail, i.Route, i.Icon, i.IconStroke, i.Tint, i.Progress, i.Value, i.Badge,
            shape = i.Shape.ToString(), severity = i.Severity.ToString(),
        }),
    });

    // Shows or hides one owner's indicators in the strip inside the Smoke window. The dock has its own switch (notify).
    [HttpPut("/api/topbar/strip/{owner}")]
    public IActionResult SetStrip(string owner, [FromBody] TopBarNotifyRequest request)
    {
        if (!TopBarOwners.IsValidName(owner))
        {
            return BadRequest(new { ok = false, error = "Unknown owner name." });
        }
        TopBarStore.SetStrip(owner, request.Enabled);
        return Ok(new { ok = true, strip = TopBarStore.StripOwners() });
    }

    // Turns one top bar icon on or off, by its key. Hiding it normally happens by right-clicking the icon itself;
    // this is how Settings gives it back.
    [HttpPut("/api/topbar/hidden/{key}")]
    public IActionResult SetHidden(string key, [FromBody] TopBarNotifyRequest request)
    {
        if (!KeyRule.IsMatch(key))
        {
            return BadRequest(new { ok = false, error = "Unknown indicator key." });
        }
        if (request.Enabled) TopBarStore.ShowIcon(key);
        else TopBarStore.HideIcon(key);
        return Ok(new { ok = true, hidden = TopBarStore.HiddenIcons() });
    }

    // Checks the key format, the token, and that the key belongs to the token's owner.
    private (string? Owner, IActionResult? Error) Authorize(string key, string? token)
    {
        if (string.IsNullOrEmpty(key) || !KeyRule.IsMatch(key))
        {
            return (null, BadRequest(new { ok = false, error = "Key must be 1-64 characters: letters, digits, '.', '-' or '_'." }));
        }

        var owner = TopBarOwners.Authenticate(token);
        if (owner is null)
        {
            return (null, Unauthorized(new { ok = false, error = $"Missing or unknown {TokenHeader}. Register a name at POST /api/topbar/owners." }));
        }
        if (!key.StartsWith(owner + ".", StringComparison.Ordinal))
        {
            return (null, StatusCode(403, new { ok = false, error = $"Keys for '{owner}' must start with '{owner}.'." }));
        }
        return (owner, null);
    }

    private static bool TryParse<T>(string? text, T fallback, out T value) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            value = fallback;
            return true;
        }
        return Enum.TryParse(text, ignoreCase: true, out value) && Enum.IsDefined(value);
    }
}
