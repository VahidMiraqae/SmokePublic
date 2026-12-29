using System.Text.Json.Serialization;

namespace Smoke.AiGateway.Models;

/// <summary>
/// One snapshot of the AI gateway, exactly as the server helper (the snapshot script) prints it:
/// strata /metrics and /v1/status, the HAProxy stats socket, today's request log tail,
/// the open connections, the monitor CSV tails, the service states and the client map.
/// Read-only: taking a snapshot sends no model request, so it never takes a slot.
/// </summary>
public sealed class Snapshot
{
    public string ServerNow { get; set; } = "";
    public MetricsDto? Metrics { get; set; }
    public StatusDto? Status { get; set; }

    /// <summary>`show stat` output from the HAProxy admin socket, header line included.</summary>
    public string Stat { get; set; } = "";

    /// <summary>Today's haproxy request log lines (the last 1500).</summary>
    public List<string> Hap { get; set; } = new();

    /// <summary>"&lt;count&gt; &lt;ip&gt;" per client with a socket open to the gateway.</summary>
    public List<string> Conns { get; set; } = new();

    /// <summary>Monitor clients-YYYYMMDD.csv tail: minute,client,... per request.</summary>
    public List<string> ClientsCsv { get; set; } = new();

    /// <summary>Last monitor load-YYYYMMDD.csv line.</summary>
    public string LoadCsv { get; set; } = "";

    public MemDto? Mem { get; set; }

    /// <summary>The overall CPU usage sampled from /proc/stat. An older snapshot script answers
    /// without the field, and then the page hides the CPU row.</summary>
    public CpuDto? Cpu { get; set; }
    public SvcDto? Svc { get; set; }

    /// <summary>ai-clients.map lines: "&lt;ip&gt;|&lt;name&gt;|...".</summary>
    public List<string> Map { get; set; } = new();

    /// <summary>
    /// The client IPs haproxy routes to the uncapped gateway_operator backend, read from the file
    /// its own operator list is kept in. An older snapshot script answers without this field, and
    /// then the page simply shows an empty list.
    /// </summary>
    public List<string> Operators { get; set; } = new();

    /// <summary>
    /// One row per GPU as the driver reports it: utilization, VRAM, temperature and power. An
    /// older snapshot script answers without this field, and then the page hides the GPU rows.
    /// </summary>
    public List<GpuDto> Gpus { get; set; } = new();

    /// <summary>
    /// The monitor's day, downsampled to five-minute buckets by the script: the busiest in-flight
    /// count of each bucket and each card's average utilisation. An older snapshot script answers
    /// without this field, and then the page hides the Today chart.
    /// </summary>
    public List<DayBucketDto> History { get; set; } = new();

    /// <summary>
    /// What each client sent today, counted from the monitor's own per-minute log: the day's
    /// total, not the recent window the request log tail gives. An older script answers without
    /// this field, and then the page hides the day's client table.
    /// </summary>
    public List<ClientDayDto> ClientsDay { get; set; } = new();
}

public sealed class MetricsDto
{
    public LiveDto? Live { get; set; }
    public TotalsDto? Totals { get; set; }
}

public sealed class TotalsDto { public long? Requests { get; set; } }

public sealed class LiveDto
{
    public string? State { get; set; }
    public int? Running { get; set; }
    public int? Queued { get; set; }
    public int? Waiting { get; set; }
    public int? Admitting { get; set; }
    public string? Phase { get; set; }
    [JsonPropertyName("prompt_tokens")] public double? PromptTokens { get; set; }
    public double? Generated { get; set; }
    [JsonPropertyName("elapsed_s")] public double? ElapsedS { get; set; }
    [JsonPropertyName("tok_s")] public double? TokS { get; set; }
    [JsonPropertyName("tok_s_mean")] public double? TokSMean { get; set; }
    public double? Reused { get; set; }
    public int? Parallel { get; set; }

    /// <summary>Requests strata counts while every slot row says idle.</summary>
    [JsonPropertyName("outside_slots")] public int? OutsideSlots { get; set; }

    public List<SlotDto> Slots { get; set; } = new();
}

public sealed class SlotDto
{
    public int Slot { get; set; }
    public string? State { get; set; }
    [JsonPropertyName("prompt_tokens")] public double? PromptTokens { get; set; }
    public double? Generated { get; set; }
    [JsonPropertyName("elapsed_s")] public double? ElapsedS { get; set; }
    [JsonPropertyName("tok_s")] public double? TokS { get; set; }

    /// <summary>Tokens this slot keeps cached between requests, so the next turn of the same session is cheaper.</summary>
    [JsonPropertyName("held_tokens")] public double? HeldTokens { get; set; }
}

public sealed class StatusDto
{
    public string? Model { get; set; }
    public string? Engine { get; set; }
    [JsonPropertyName("uptime_s")] public double? UptimeS { get; set; }
    public ActivityDto? Activity { get; set; }
    public ContextDto? Context { get; set; }
}

public sealed class ContextDto
{
    [JsonPropertyName("max_positions")] public int? MaxPositions { get; set; }
}

public sealed class ActivityDto
{
    public int? Requests { get; set; }
    [JsonPropertyName("in_flight")] public int? InFlight { get; set; }
}

public sealed class SvcDto
{
    public string Haproxy { get; set; } = "";
    public string Strata { get; set; } = "";
    public string Monitor { get; set; } = "";
    public string Litellm { get; set; } = "";
}

public sealed class MemDto
{
    public double RamTotal { get; set; }
    public double RamAvail { get; set; }
    public double SwapTotal { get; set; }
    public double SwapUsed { get; set; }
    public double SwapFree { get; set; }
}

/// <summary>One CPU reading as /proc/stat reports it: the busy percentage over the sample window.</summary>
public sealed class CpuDto
{
    public double? UsagePct { get; set; }
}

/// <summary>
/// One GPU as the driver reports it (nvidia-smi). A value the card does not report arrives as
/// null, and the page shows only what is there.
/// </summary>
public sealed class GpuDto
{
    public int? Index { get; set; }
    public string? Name { get; set; }
    public double? UtilPct { get; set; }
    public double? MemUsedMiB { get; set; }
    public double? MemTotalMiB { get; set; }
    public double? TempC { get; set; }
    public double? PowerW { get; set; }
}

/// <summary>One five-minute bucket of the monitor's day, as the script downsamples it.</summary>
public sealed class DayBucketDto
{
    [JsonPropertyName("t")] public string? T { get; set; }
    [JsonPropertyName("inFlight")] public int InFlight { get; set; }
    [JsonPropertyName("gpu0Util")] public double Gpu0Util { get; set; }
    [JsonPropertyName("gpu1Util")] public double Gpu1Util { get; set; }
}

/// <summary>What one client sent today, counted from the monitor's per-minute log.</summary>
public sealed class ClientDayDto
{
    [JsonPropertyName("ip")] public string? Ip { get; set; }
    [JsonPropertyName("requests")] public int Requests { get; set; }
}
