using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace Smoke.Web.Controllers;

/// <summary>
/// MCP endpoint for tools such as Claude Code (Streamable HTTP, JSON responses only). Loopback only, like the rest of
/// the Smoke API, so it needs no token.
/// </summary>
[ApiController]
public class McpController : ControllerBase
{
    private const string ProtocolVersion = "2025-06-18";
    private const string ClockPattern = "^([01][0-9]|2[0-3]):[0-5][0-9]$";

    private static readonly object ReportUsageTool = new
    {
        name = "report_usage",
        description = "Saves Claude's usage limits to Smoke's Usage page. Send only the values you know; the others stay as they are.",
        inputSchema = new
        {
            type = "object",
            properties = new
            {
                fiveHourUsedPercent = new { type = "number", minimum = 0, maximum = 100, description = "Percent of the 5-hour allowance already used." },
                fiveHourResetTime = new { type = "string", pattern = ClockPattern, description = "Clock time of the next 5-hour reset, HH:mm local time." },
                weeklyUsedPercent = new { type = "number", minimum = 0, maximum = 100, description = "Percent of the weekly allowance already used." },
                weeklyResetDay = new { type = "integer", minimum = 0, maximum = 6, description = "Weekday of the weekly reset: 0 = Sunday ... 6 = Saturday." },
                weeklyResetTime = new { type = "string", pattern = ClockPattern, description = "Clock time of the weekly reset, HH:mm local time." },
            },
            additionalProperties = false,
        },
    };

    [HttpGet("/mcp")]
    public IActionResult Get() => StatusCode(405);

    [HttpPost("/mcp")]
    public IActionResult Post([FromBody] JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object || !message.TryGetProperty("method", out var methodEl) || methodEl.ValueKind != JsonValueKind.String)
            return Failure(null, -32600, "Invalid request.");

        // A message without an id is a notification: it gets no reply.
        if (!message.TryGetProperty("id", out var idEl)) return StatusCode(202);
        object id = idEl.Clone();

        var @params = message.TryGetProperty("params", out var p) ? p : default;
        switch (methodEl.GetString())
        {
            case "initialize":
                return Result(id, new
                {
                    protocolVersion = ProtocolVersion,
                    capabilities = new { tools = new { } },
                    serverInfo = new { name = "Smoke", version = "1.0" },
                });
            case "ping":
                return Result(id, new { });
            case "tools/list":
                return Result(id, new { tools = new[] { ReportUsageTool } });
            case "tools/call":
                return CallTool(id, @params);
            default:
                return Failure(id, -32601, "Method not found.");
        }
    }

    private IActionResult CallTool(object id, JsonElement @params)
    {
        var name = @params.ValueKind == JsonValueKind.Object && @params.TryGetProperty("name", out var n) ? n.GetString() : null;
        if (name != "report_usage") return Failure(id, -32602, $"Unknown tool: {name}.");

        var args = @params.TryGetProperty("arguments", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
        UsageReport report;
        try
        {
            report = args.ValueKind == JsonValueKind.Object
                ? JsonSerializer.Deserialize<UsageReport>(args.GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new UsageReport()
                : new UsageReport();
        }
        catch (JsonException)
        {
            return ToolError(id, "The arguments do not match the report_usage schema.");
        }

        var error = UsageController.Apply(report, out var usage);
        if (error is not null) return ToolError(id, error);
        return Result(id, new
        {
            content = new[] { new { type = "text", text = $"Usage saved: {usage!.ToJsonString()}" } },
            isError = false,
        });
    }

    private static IActionResult Result(object? id, object result) =>
        new JsonResult(new { jsonrpc = "2.0", id, result });

    private static IActionResult Failure(object? id, int code, string message) =>
        new JsonResult(new { jsonrpc = "2.0", id, error = new { code, message } });

    // A tool that ran but failed is reported in the result, as the MCP spec asks, not as a protocol error.
    private static IActionResult ToolError(object id, string message) =>
        Result(id, new { content = new[] { new { type = "text", text = message } }, isError = true });
}
