namespace Smoke.AiGateway.Models;

/// <summary>How sure the slot -> client guess is. Drives the colour of the badge.</summary>
public enum GuessLevel { Unknown, Weak, Guess, Confident }

/// <summary>
/// The name shown on a slot card plus why. <paramref name="Name"/> is the client, empty when the
/// card has nothing to name; <paramref name="Note"/> is the reason, shown next to it in muted text.
/// </summary>
public sealed record SlotAttrib(string Level, string Name, string? Alt, string Note);

/// <summary>One engine slot (or the "outside the slot table" card) as the page draws it.</summary>
public sealed record GatewaySlot(
    string Title,
    bool Busy,
    string State,
    string Tone,
    double? TokS,
    double SpeedPct,
    double? PromptTokens,
    double? Generated,
    double? ElapsedS,
    double? HeldTokens,
    double KvPct,
    SlotAttrib? Attrib);

public sealed record GatewayQueue(string Name, int Running, int Limit, int Waiting, int Deepest);

public sealed record GatewayService(string Name, string State, bool Ok);

public sealed record GatewayClient(string Name, string Ip, int Sockets);

public sealed record GatewayTraffic(string Name, string Ip, int Count, string LastAt);

public sealed record GatewayMemory(double RamUsed, double RamTotal, double RamAvail, double SwapUsed, double SwapTotal);

/// <summary>The machine's CPU as the page draws it: the busy percentage over the sample window.</summary>
public sealed record GatewayCpu(double UsagePct);

/// <summary>One GPU on the server as the page draws it: what the driver reports of utilization, VRAM, temperature and power.</summary>
public sealed record GatewayGpu(int? Index, string Name, double? UtilPct, double? MemUsedMiB, double? MemTotalMiB, double? TempC, double? PowerW);

public sealed record GatewayHeader(
    double TokS,
    int Running,
    int Slots,
    string Phase,
    string? Model,
    string? Engine,
    long Requests,
    int StrataQueue);

public sealed record GatewayTotals(long RequestsToday, long HeldByCap, int LongestHoldMs);

/// <summary>One point of the tok/s history, so the page can draw the curve without keeping state itself.</summary>
public sealed record GatewayPoint(string At, double TokS);

/// <summary>One five-minute bucket of the monitor's day: the busiest in-flight count of the bucket
/// and each card's average utilisation, as the Today panel draws it.</summary>
public sealed record GatewayDayBucket(string At, int InFlight, double Gpu0Util, double Gpu1Util);

/// <summary>What one client sent today, counted from the monitor's own per-minute log.</summary>
public sealed record GatewayClientDay(string Name, string Ip, int Requests);

/// <summary>Everything the AI gateway page shows, built from one snapshot by <see cref="Services.GatewayViewBuilder"/>.</summary>
public sealed record GatewayView(
    string FetchedAt,
    string ServerNow,
    GatewayHeader? Header,
    IReadOnlyList<GatewaySlot> Slots,
    IReadOnlyList<GatewayQueue> Queues,
    IReadOnlyList<GatewayService> Services,
    string? Monitor,
    GatewayMemory? Memory,
    GatewayCpu? Cpu,
    IReadOnlyList<GatewayGpu> Gpus,
    IReadOnlyList<GatewayClient> Clients,
    IReadOnlyList<GatewayTraffic> Traffic,
    GatewayTotals Totals,
    IReadOnlyList<GatewayPoint> History,
    IReadOnlyList<GatewayDayBucket> Today,
    IReadOnlyList<GatewayClientDay> ClientsDay,
    IReadOnlyList<string> Operators);
