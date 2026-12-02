using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Smoke.Data;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

public sealed class UsageReport
{
    /// <summary>Percent of the 5-hour allowance already used (0-100).</summary>
    public double? FiveHourUsedPercent { get; set; }
    /// <summary>Clock time of the next 5-hour reset, "HH:mm" local time.</summary>
    public string? FiveHourResetTime { get; set; }
    /// <summary>Percent of the weekly allowance already used (0-100).</summary>
    public double? WeeklyUsedPercent { get; set; }
    /// <summary>Weekday of the weekly reset: 0 = Sunday ... 6 = Saturday.</summary>
    public int? WeeklyResetDay { get; set; }
    /// <summary>Clock time of the weekly reset, "HH:mm" local time.</summary>
    public string? WeeklyResetTime { get; set; }
}

/// <summary>Lets Claude Code report its token usage to the Usage page. Only the fields sent are changed.</summary>
[ApiController]
public class UsageController : ControllerBase
{
    private const string Key = "ashort.usage";

    [HttpPost("/api/usage/report")]
    public IActionResult Report([FromBody] UsageReport report)
    {
        var error = Apply(report, out var result);
        return error is null ? Ok(result) : BadRequest(new { error = new { message = error } });
    }

    /// <summary>Checks and saves a report. Returns the error message, or null with the saved usage in <paramref name="result"/>.</summary>
    public static string? Apply(UsageReport report, out JsonObject? result)
    {
        result = null;
        if (report.FiveHourUsedPercent is < 0 or > 100) return "fiveHourUsedPercent must be 0-100.";
        if (report.WeeklyUsedPercent is < 0 or > 100) return "weeklyUsedPercent must be 0-100.";
        if (report.WeeklyResetDay is < 0 or > 6) return "weeklyResetDay must be 0-6 (0 = Sunday).";
        if (report.FiveHourResetTime is not null && !IsClock(report.FiveHourResetTime)) return "fiveHourResetTime must be HH:mm.";
        if (report.WeeklyResetTime is not null && !IsClock(report.WeeklyResetTime)) return "weeklyResetTime must be HH:mm.";

        // Read-modify-write under the store lock, so a save from the Usage page cannot be lost between the read and the write.
        JsonObject? saved = null;
        KvStore.Update(Key, current =>
        {
            var root = ParseObject(current);
            var five = Section(root, "five");
            var week = Section(root, "week");

            if (report.FiveHourUsedPercent is { } fivePct) five["used"] = fivePct.ToString(CultureInfo.InvariantCulture);
            if (report.FiveHourResetTime is not null) five["time"] = report.FiveHourResetTime;
            if (report.WeeklyUsedPercent is { } weekPct) week["used"] = weekPct.ToString(CultureInfo.InvariantCulture);
            if (report.WeeklyResetDay is { } day) week["day"] = day.ToString(CultureInfo.InvariantCulture);
            if (report.WeeklyResetTime is not null) week["time"] = report.WeeklyResetTime;

            saved = root;
            return root.ToJsonString();
        });
        result = saved;
        return null;
    }

    private static JsonObject ParseObject(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new JsonObject();
        try { return JsonNode.Parse(text) as JsonObject ?? new JsonObject(); }
        catch (JsonException) { return new JsonObject(); }
    }

    private static JsonObject Section(JsonObject root, string name)
    {
        if (root[name] is JsonObject existing) return existing;
        var created = new JsonObject();
        root[name] = created;
        return created;
    }

    private static bool IsClock(string text) =>
        text.Length == 5 && text[2] == ':' &&
        int.TryParse(text[..2], NumberStyles.None, CultureInfo.InvariantCulture, out var h) && h is >= 0 and <= 23 &&
        int.TryParse(text[3..], NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m is >= 0 and <= 59;
}
