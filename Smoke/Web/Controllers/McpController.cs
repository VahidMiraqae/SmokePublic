using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Smoke.Hoster.Core;
using Smoke.Machine;
using Smoke.Search.Models;
using Smoke.Search.Services;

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

    // The MCP instructions field: clients such as OpenCode put it into the agent's system prompt, so the
    // guidance travels with the published server and the agent learns how to use the tools from it,
    // without any document being installed anywhere. Kept short because it sits in every system prompt.
    private const string Instructions =
        "Smoke runs on the user's own computer; its tools need no API keys. " +
        "google_search searches Google through a browser on this computer: a normal search answers in a few seconds. " +
        "If Google asks for a captcha, Smoke's window opens for the user to answer it and stays open for a minute; " +
        "an unanswered captcha comes back as a captcha error, so offer to run it again with show: true and have the user answer it in the window. " +
        "A 'no result' answer means no browser was found or Google did not answer; SMOKE_BROWSER_PATH can point Smoke at one browser. " +
        "hoster_publish and hoster_start can take minutes; hoster_delete needs confirm: true. " +
        "disk_size and disk_children measure the disk the way Smoke's Disk page does.";
    private readonly HosterManager _hoster;
    private readonly IGoogleSearch _search;

    public McpController(HosterManager hoster, IGoogleSearch search)
    {
        _hoster = hoster;
        _search = search;
    }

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

    private static readonly object GoogleSearchTool = new
    {
        name = "google_search",
        description = "Searches Google and returns the result titles, addresses and the text under them. It uses a browser on this computer, so it needs no search API key. The page works in a hidden window; set show to true to see it, and if Google asks for a captcha its own window opens by itself for the user to answer. An unanswered captcha comes back as a captcha, not as no results.",
        inputSchema = new
        {
            type = "object",
            properties = new
            {
                query = new { type = "string", description = "What to search for." },
                count = new { type = "integer", minimum = 1, maximum = 10, description = "How many results to return. 5 by default." },
                show = new { type = "boolean", description = "Show Smoke's search window while the page loads. Off by default; a captcha opens it by itself." },
            },
            required = new[] { "query" },
            additionalProperties = false,
        },
    };

    private static readonly object PortSchema = new { type = "integer", minimum = 1, maximum = 65535, description = "Port of the host." };
    private static readonly object ProjectDirectorySchema = new { type = "string", description = "Project folder: the folder with exactly one .csproj." };
    private static readonly object PublishSchema = new { type = "boolean", description = "Publish the project before starting it." };
    private static readonly object ConfirmSchema = new { type = "boolean", description = "Must be true, because the host folder is deleted." };

    // Tool arguments are read case-insensitively; results use camelCase, as the Smoke API does.
    private static readonly JsonSerializerOptions HosterJson = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    // The Hoster section's operations, run through HosterManager as the Hoster page does.
    private static readonly object[] HosterTools =
    {
        Tool("hoster_list",
            "Lists the hosts on Smoke's Hoster page: port, whether it runs (at http://localhost:<port>), project folder, git branch and commit, and last publish time.",
            new { }),
        Tool("hoster_add",
            "Adds a host for a port with its project folder. Publish and start it with hoster_start (publish: true).",
            new { port = PortSchema, projectDirectory = ProjectDirectorySchema },
            "port", "projectDirectory"),
        Tool("hoster_set_project",
            "Changes the project folder of an existing host. It takes effect on the next publish.",
            new { port = PortSchema, projectDirectory = ProjectDirectorySchema },
            "port", "projectDirectory"),
        Tool("hoster_publish",
            "Publishes a host's project into its host folder with dotnet publish, without starting it. A running host is stopped first. Can take minutes.",
            new { port = PortSchema },
            "port"),
        Tool("hoster_start",
            "Starts a host from its last publish. Set publish to true to publish first. Starting a running host restarts it. Publishing can take minutes.",
            new { port = PortSchema, publish = PublishSchema },
            "port"),
        Tool("hoster_stop",
            "Stops a running host.",
            new { port = PortSchema },
            "port"),
        Tool("hoster_log",
            "Returns the last 200 lines of a host's console output since it was last started.",
            new { port = PortSchema },
            "port"),
        Tool("hoster_delete",
            "Stops a host and permanently deletes its host folder. Nothing is deleted unless confirm is true.",
            new { port = PortSchema, confirm = ConfirmSchema },
            "port", "confirm"),
    };

    private static readonly object PathSchema = new { type = "string", description = "Full path, for example C:\\Users\\Public\\Downloads." };
    private static readonly object TakeSchema = new { type = "integer", minimum = 1, maximum = 50, description = "How many subfolders to report. 15 by default." };

    // Sizes, measured the way the Disk page measures them (see DiskUsage), so the answer matches what Smoke shows.
    private static readonly object[] DiskTools =
    {
        Tool("disk_size",
            "Sizes one file or folder in bytes. Windows stores much of itself as hardlinks, so a folder that shares its data says so instead of looking bigger than the disk. A big folder is counted for up to 30 seconds; if that runs out the answer says it is a lower bound.",
            new { path = PathSchema },
            "path"),
        Tool("disk_children",
            "Sizes the folders inside one folder, biggest first, like the FolderSizes app: name, full path, bytes and file count for each. Use it to find what is holding the space.",
            new { path = PathSchema, take = TakeSchema },
            "path"),
    };

    // The system report the System info page shows: the hardware of this PC, its drivers and services, and the
    // software installed on it. Same collector, same text as the page copies.
    private static readonly object SectionSchema = new
    {
        type = "string",
        description = "One section of the report, for example overview, processors, memory, graphics, monitors, storage, volumes, network, ipconfig, devices, drivers, kernelDrivers, services, autostart, software or patches. Omit it for the whole report.",
    };
    private static readonly object FormatSchema = new { type = "string", @enum = new[] { "markdown", "json" }, description = "markdown (the default) or json." };
    private static readonly object RefreshSchema = new { type = "boolean", description = "Re-read the machine instead of answering from the snapshot Smoke keeps for 10 minutes." };

    private static readonly object SystemInfoTool = Tool("system_info",
        "Describes this computer: hardware (CPU, memory, graphics, monitors, disks, volumes, network adapters and their IP configuration), its devices and drivers, kernel drivers, services, startup programs, installed software and patches. It is the same report the System info page shows, so pass section to ask for one part - the drivers and software tables are long.",
        new { section = SectionSchema, format = FormatSchema, refresh = RefreshSchema });

    private static readonly object[] AllTools = [ReportUsageTool, GoogleSearchTool, SystemInfoTool, .. DiskTools, .. HosterTools];

    private static object Tool(string name, string description, object properties, params string[] required)
    {
        if (required.Length == 0)
            return new { name, description, inputSchema = new { type = "object", properties, additionalProperties = false } };
        return new { name, description, inputSchema = new { type = "object", properties, required, additionalProperties = false } };
    }

    [HttpGet("/mcp")]
    public IActionResult Get() => StatusCode(405);

    [HttpPost("/mcp")]
    public async Task<IActionResult> Post([FromBody] JsonElement message)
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
                    instructions = Instructions,
                });
            case "ping":
                return Result(id, new { });
            case "tools/list":
                return Result(id, new { tools = AllTools });
            case "tools/call":
                return await CallTool(id, @params);
            default:
                return Failure(id, -32601, "Method not found.");
        }
    }

    private async Task<IActionResult> CallTool(object id, JsonElement @params)
    {
        var name = @params.ValueKind == JsonValueKind.Object && @params.TryGetProperty("name", out var n) ? n.GetString() : null;
        var args = @params.TryGetProperty("arguments", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
        if (name is not null && name.StartsWith("hoster_", StringComparison.Ordinal)) return await CallHosterTool(id, name, args);
        if (name is not null && name.StartsWith("disk_", StringComparison.Ordinal)) return CallDiskTool(id, name, args);
        if (name == "google_search") return await CallSearchTool(id, args);
        if (name == "system_info") return await CallSystemInfoTool(id, args);
        if (name != "report_usage") return Failure(id, -32602, $"Unknown tool: {name}.");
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

    // The read walks the device tree, so it runs off the request thread like the page's does.
    private async Task<IActionResult> CallSystemInfoTool(object id, JsonElement args)
    {
        string? section = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("section", out var s) && s.ValueKind == JsonValueKind.String
            ? s.GetString()
            : null;
        bool asJson = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("format", out var f) && f.ValueKind == JsonValueKind.String &&
            string.Equals(f.GetString(), "json", StringComparison.OrdinalIgnoreCase);
        bool refresh = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("refresh", out var r) && r.ValueKind == JsonValueKind.True;

        try
        {
            var inventory = await Task.Run(() => SystemInventory.Get(refresh));
            if (section is not null && inventory.Find(section) is null)
                return ToolError(id, $"No section '{section}'. The report has: {string.Join(", ", inventory.Sections.Select(s => s.Id))}.");

            string text = asJson
                ? JsonSerializer.Serialize(inventory, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true })
                : SystemReport.Markdown(inventory, section);
            return ToolText(id, text);
        }
        catch (Exception ex)
        {
            return ToolError(id, ex.Message);
        }
    }

    private async Task<IActionResult> CallSearchTool(object id, JsonElement args)
    {
        string? query = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("query", out var q) ? q.GetString() : null;
        if (string.IsNullOrWhiteSpace(query)) return ToolError(id, "google_search needs a query.");
        int count = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("count", out var c) && c.TryGetInt32(out int requested)
            ? Math.Clamp(requested, 1, 10)
            : 5;
        bool show = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("show", out var s) && s.ValueKind == JsonValueKind.True;

        try
        {
            SearchOutcome outcome = await _search.SearchAsync(query, count, show);
            if (outcome.Hits.Count == 0)
                return ToolError(id, outcome.CaptchaAsked
                    ? "Google stopped for a captcha and nobody answered it. Run the search with show: true and answer it in Smoke's own window."
                    : "No result: no browser was found, or Google did not answer. SMOKE_BROWSER_PATH can point to one.");
            return ToolText(id, FormatHits(outcome.Hits));
        }
        catch (Exception ex)
        {
            return ToolError(id, ex.Message);
        }
    }

    // Sizes come from the same measurement the Disk page uses, with the same time budget, so the tool and the page
    // never disagree: a folder that cannot be counted in time is reported as a lower bound rather than as small.
    private const int DiskBudgetSeconds = 30;

    private static IActionResult CallDiskTool(object id, string name, JsonElement args)
    {
        var path = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("path", out var p) ? p.GetString() : null;
        if (string.IsNullOrWhiteSpace(path)) return ToolError(id, $"{name} needs a path.");
        var deadline = DateTime.UtcNow.AddSeconds(DiskBudgetSeconds);
        try
        {
            if (name == "disk_size")
            {
                // File is ControllerBase's own method here, so the check is written out.
                if (!System.IO.File.Exists(path) && !Directory.Exists(path)) return ToolError(id, $"There is nothing at {path}.");
                // The same skip the Disk page's folder browser uses: the sandbox layer copies under
                // \Containers\Layers\ are placeholders with no clusters behind them, and counting them makes
                // Windows look gigabytes bigger than the disk.
                var measured = DiskUsage.Measure(path, deadline, DiskUsage.IsSandboxLayerFiles);
                var text = $"{path}: {Size(measured.Bytes)} ({measured.Bytes:N0} bytes, {measured.Files:N0} files)";
                if (!measured.Complete) text += $" - counting stopped after {DiskBudgetSeconds} seconds, so this is a lower bound";
                if (measured.Shared) text += " - much of it is shared with other folders (hardlinks), so deleting it would free less";
                return ToolText(id, text);
            }
            if (name != "disk_children") return Failure(id, -32602, $"Unknown tool: {name}.");

            int take = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("take", out var t) && t.TryGetInt32(out int requested)
                ? Math.Clamp(requested, 1, 50)
                : 15;
            var children = DiskUsage.Children(path, take, deadline);
            if (children.Count == 0) return ToolText(id, $"{path} has no folders inside it.");
            var rows = children.Select(c =>
                $"{c.Name}: {Size(c.Bytes)} ({c.Bytes:N0} bytes, {c.Files:N0} files){(c.Complete ? "" : ", a lower bound (out of time)")}{(c.Shared ? ", much shared (hardlinks)" : "")}\n    {c.Path}");
            return ToolText(id, string.Join("\n", rows));
        }
        catch (Exception ex)
        {
            // The path exists but Windows will not list it, or the count failed: report it as the tool's result.
            return ToolError(id, ex.Message);
        }
    }

    private static string Size(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double amount = bytes;
        int unit = 0;
        while (amount >= 1024 && unit < units.Length - 1)
        {
            amount /= 1024;
            unit++;
        }
        return unit == 0 ? $"{amount:N0} {units[unit]}" : $"{amount:0.##} {units[unit]}";
    }

    private static string FormatHits(IReadOnlyList<SearchHit> hits)
    {
        var lines = new List<string>();
        for (int i = 0; i < hits.Count; i++)
        {
            lines.Add($"{i + 1}. {hits[i].Title}");
            lines.Add($"   {hits[i].Url}");
            if (hits[i].Snippet.Length > 0) lines.Add($"   {hits[i].Snippet}");
        }

        return string.Join("\n", lines);
    }

    private async Task<IActionResult> CallHosterTool(object id, string name, JsonElement args)
    {
        HosterToolArgs toolArgs;
        try
        {
            toolArgs = args.ValueKind == JsonValueKind.Object
                ? JsonSerializer.Deserialize<HosterToolArgs>(args.GetRawText(), HosterJson) ?? new HosterToolArgs()
                : new HosterToolArgs();
        }
        catch (JsonException)
        {
            return ToolError(id, $"The arguments do not match the {name} schema.");
        }

        try
        {
            string? text = await RunHosterTool(name, toolArgs);
            return text is null ? Failure(id, -32602, $"Unknown tool: {name}.") : ToolText(id, text);
        }
        catch (Exception ex)
        {
            // The tool ran and failed, for example for a port that does not exist: report it in the result.
            return ToolError(id, ex.Message);
        }
    }

    /// <summary>Runs one hoster_* tool. Returns null when the name is not a hoster tool.</summary>
    private async Task<string?> RunHosterTool(string name, HosterToolArgs a)
    {
        switch (name)
        {
            case "hoster_list":
                return JsonSerializer.Serialize(_hoster.GetState(), HosterJson);
            case "hoster_add":
                await _hoster.AddPortAsync(a.Port, a.ProjectDirectory);
                return $"Host {a.Port} added. Publish and start it with hoster_start (publish: true).";
            case "hoster_set_project":
                _hoster.SetPortProjectDirectory(a.Port, a.ProjectDirectory);
                return $"Project folder of host {a.Port} set to {a.ProjectDirectory}.";
            case "hoster_publish":
                await _hoster.PublishAsync(a.Port);
                return $"Host {a.Port} published. It is not running; start it with hoster_start.";
            case "hoster_start":
                await _hoster.StartAsync(a.Port, a.Publish);
                return $"Host {a.Port} is running at http://localhost:{a.Port}.";
            case "hoster_stop":
                await _hoster.StopAsync(a.Port);
                return $"Host {a.Port} stopped.";
            case "hoster_log":
                return LastLines(_hoster.GetLog(a.Port), 200);
            case "hoster_delete":
                if (!a.Confirm)
                    throw new InvalidOperationException($"Deleting host {a.Port} stops it and permanently deletes its folder. Call again with confirm set to true.");
                await _hoster.DeletePortAsync(a.Port);
                return $"Host {a.Port} deleted.";
            default:
                return null;
        }
    }

    private static string LastLines(string text, int count) =>
        text.Length == 0 ? "(no output yet)" : string.Join("\n", text.Split('\n').TakeLast(count));

    private static IActionResult Result(object? id, object result) =>
        new JsonResult(new { jsonrpc = "2.0", id, result });

    private static IActionResult Failure(object? id, int code, string message) =>
        new JsonResult(new { jsonrpc = "2.0", id, error = new { code, message } });

    // A tool that ran but failed is reported in the result, as the MCP spec asks, not as a protocol error.
    private static IActionResult ToolError(object id, string message) =>
        Result(id, new { content = new[] { new { type = "text", text = message } }, isError = true });

    private static IActionResult ToolText(object id, string text) =>
        Result(id, new { content = new[] { new { type = "text", text } }, isError = false });
}

/// <summary>Arguments of the hoster_* MCP tools. Each tool reads only the fields it needs.</summary>
public sealed class HosterToolArgs
{
    public int Port { get; set; }
    public string ProjectDirectory { get; set; } = string.Empty;
    public bool Publish { get; set; }
    public bool Confirm { get; set; }
}
