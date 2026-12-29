using System.Globalization;
using System.Text.RegularExpressions;
using Smoke.AiGateway.Models;

namespace Smoke.AiGateway.Services;

/// <summary>
/// Turns one raw snapshot into what the AI gateway page shows.
///
/// The engine does not say who is using a slot, so the name on a busy slot is a join, not a tag
/// (see <see cref="Attributor"/>). Clues are added on top of that join, and rules take names away:
///  - a slot that starts again while it still holds the cache of the last request continues that
///    same conversation, which is stronger than any timing guess;
///  - a client with N sockets open cannot be shown on more than N slot cards at once: live claims
///    beyond N are replaced with "not this client", and while all N sockets are busy the name
///    remembered on an idle card is hidden;
///  - the client seen on an idle slot is remembered between refreshes, because the next turn of a
///    conversation usually comes back to the same slot and its cache;
///  - a client with no socket open cannot be running anywhere, so every name remembered for it is
///    dropped when the build starts.
///
/// All of that needs to remember the previous snapshot, so this is an instance kept by
/// <see cref="Core.GatewayManager"/>, not a static helper.
/// </summary>
public sealed class GatewayViewBuilder
{
    /// <summary>Points of the tok/s curve kept for the page (one per snapshot).</summary>
    private const int HistoryMax = 120;

    private static readonly Regex QueueHeld = new(@"queue (\d+) ms", RegexOptions.Compiled);

    private readonly Dictionary<int, SlotOwner> _owners = new();
    private readonly Dictionary<int, double> _heldOf = new();
    private readonly List<GatewayPoint> _history = new();

    public IReadOnlyList<GatewayPoint> History => _history;
    public IReadOnlyCollection<SlotOwner> Owners => _owners.Values;

    /// <summary>Re-adds the owners saved by an earlier run, so an idle slot keeps its last client across restarts.</summary>
    public void RestoreOwners(IEnumerable<SlotOwner> saved)
    {
        foreach (var o in saved)
            if (o.Slot >= 0 && !string.IsNullOrWhiteSpace(o.Name)) _owners[o.Slot] = o;
    }

    public GatewayView Build(Snapshot s, GatewaySettings cfg)
    {
        var attributor = new Attributor(s);
        var nowSrv = attributor.ServerNow;
        var live = s.Metrics?.Live;
        var header = BuildHeader(s, live);
        AddHistory(nowSrv, header?.TokS ?? 0);

        return new GatewayView(
            FetchedAt: DateTime.Now.ToString("HH:mm:ss"),
            ServerNow: s.ServerNow,
            Header: header,
            Slots: BuildSlots(s, live, cfg, attributor, nowSrv),
            Queues: BuildQueues(s.Stat),
            Services: BuildServices(s),
            Monitor: BuildMonitorLine(s.LoadCsv),
            Memory: BuildMemory(s.Mem),
            Cpu: BuildCpu(s.Cpu),
            Gpus: BuildGpus(s.Gpus),
            Clients: BuildClients(s.Conns, attributor),
            Traffic: BuildTraffic(s.ClientsCsv, nowSrv, attributor, cfg.SafeTrafficMinutes()),
            Totals: BuildTotals(s),
            History: _history.ToArray(),
            Today: BuildToday(s.History),
            ClientsDay: BuildClientsDay(s.ClientsDay, attributor),
            Operators: s.Operators);
    }

    // ---- the day: the monitor's own log, downsampled by the script ----
    // An older snapshot script answers without these fields, and the lists stay empty: the page
    // hides the chart and the day's table instead of drawing nothing as if it were data.
    internal static IReadOnlyList<GatewayDayBucket> BuildToday(List<DayBucketDto> rows) =>
        rows.Where(r => !string.IsNullOrWhiteSpace(r.T))
            .Select(r => new GatewayDayBucket(r.T!, r.InFlight, r.Gpu0Util, r.Gpu1Util))
            .ToList();

    internal static IReadOnlyList<GatewayClientDay> BuildClientsDay(List<ClientDayDto> rows, Attributor attributor) =>
        rows.Where(r => !string.IsNullOrWhiteSpace(r.Ip))
            .Select(r => new GatewayClientDay(attributor.Name(r.Ip!), r.Ip!, r.Requests))
            .ToList();

    // ---- header: the engine as a whole ----
    private static GatewayHeader? BuildHeader(Snapshot s, LiveDto? live)
    {
        if (live is null) return null;
        var busy = live.Slots.Where(x => x.State != "idle").ToList();
        var total = live.TokS ?? 0;
        // strata reports the total only while it decodes; adding the slots covers the moments it does not.
        if (total == 0) total = busy.Sum(x => x.TokS ?? 0);
        var running = live.Running ?? busy.Count;
        return new GatewayHeader(
            TokS: total,
            Running: running,
            Slots: live.Slots.Count,
            Phase: running > 0 ? live.Phase ?? live.State ?? "busy" : "",
            Model: s.Status?.Model,
            Engine: s.Status?.Engine,
            Requests: s.Metrics?.Totals?.Requests ?? 0,
            StrataQueue: (live.Queued ?? 0) + (live.Waiting ?? 0));
    }

    // ---- one card per engine slot ----
    private List<GatewaySlot> BuildSlots(Snapshot s, LiveDto? live, GatewaySettings cfg, Attributor attributor, DateTimeOffset nowSrv)
    {
        // A client with no socket open cannot be running anywhere: every name remembered for one of
        // its slots is stale, so it goes. Otherwise an idle card keeps showing a ghost, and the cache
        // rule hands that name to whatever new request lands on the slot. The connection list is
        // trusted as it comes: a snapshot that reports zero connections wipes the memory, and it
        // re-accumulates as soon as busy slots are attributed again.
        foreach (var slotNo in _owners.Keys.ToList())
            if (attributor.SocketsFor(_owners[slotNo].Name) == 0)
                _owners.Remove(slotNo);

        var ctxMax = s.Status?.Context?.MaxPositions ?? 262_144;
        var scaleTok = Math.Max(100.0, (live?.Slots ?? new List<SlotDto>()).Select(x => x.TokS ?? 0).DefaultIfEmpty(0).Max() * 1.15);

        var slots = new List<GatewaySlot>();
        var claims = new List<(int Index, int Slot, string Name, int Strength)>();
        var anyBusy = false;

        foreach (var sl in live?.Slots ?? new List<SlotDto>())
        {
            var isBusy = sl.State != "idle";
            anyBusy |= isBusy;
            var tone = "idle";
            var state = "idle";
            double? tokS = null;
            double speedPct = 0;
            double kvPct = 0;
            SlotAttrib? attrib = null;

            if (!isBusy)
            {
                kvPct = Math.Clamp((sl.HeldTokens ?? 0) * 100.0 / ctxMax, 0, 100);
                // Remember what an idle slot still holds: the next request that fits this cache continues the same session.
                if ((sl.HeldTokens ?? 0) > 1000) _heldOf[sl.Slot] = sl.HeldTokens ?? 0;
                else _heldOf.Remove(sl.Slot);
                if (_owners.TryGetValue(sl.Slot, out var own))
                {
                    attrib = new SlotAttrib(LevelKey(own.Level), own.Name, null, OwnerNote(own));
                    // A memory, not a live claim: it enters the socket cap at strength 0, so a busy
                    // slot of the same client keeps the name when the sockets run out.
                    claims.Add((slots.Count, sl.Slot, own.Name, 0));
                }
            }
            else
            {
                var t = sl.TokS ?? 0;
                tokS = t;
                state = sl.State ?? "?";
                // A running row can report the cache it is working from; keep it so the next turn of the
                // same session is recognised even when the slot never shows an idle row in between.
                if ((sl.HeldTokens ?? 0) > 1000) _heldOf[sl.Slot] = sl.HeldTokens ?? 0;
                // "reading" is the phase before any token is out, so a slow rate there is normal, not a stall.
                tone = state == "reading" ? "warn" : (t >= 20 ? "ok" : t >= 8 ? "warn" : "bad");
                speedPct = Math.Clamp(t * 100.0 / scaleTok, 2, 100);

                // Strongest clue: this request is covered by the very cache the slot holds, so it is the
                // same conversation. The cache must cover most of the prompt, otherwise any larger new
                // session would "inherit" the old owner.
                var heldPrev = _heldOf.TryGetValue(sl.Slot, out var hv) ? hv : 0;
                var prompt = sl.PromptTokens ?? 0;
                SlotOwner? prev = null;
                // Both directions. The cache has to cover most of the prompt, or any larger new session
                // would inherit the old owner; and the prompt has to be a real part of the cached session,
                // or a short new conversation that lands on a slot with a big cache is named as the old
                // client's, confidently. The second side is looser because the cache also holds what the
                // last turn generated, which a new prompt can legitimately be smaller than.
                var kvCont = heldPrev > 1000 && prompt > 0 &&
                             heldPrev >= 0.85 * prompt && prompt >= 0.5 * heldPrev &&
                             _owners.TryGetValue(sl.Slot, out prev);
                if (kvCont)
                {
                    var own = prev!;
                    attrib = new SlotAttrib("confident", own.Name, null, "continues the session whose cache this slot holds");
                    claims.Add((slots.Count, sl.Slot, own.Name, 3));
                    if (own.Level != GuessLevel.Confident)
                        _owners[sl.Slot] = own with { Level = GuessLevel.Confident, At = DateTime.Now };
                }
                else
                {
                    var g = attributor.ForStart(nowSrv - TimeSpan.FromSeconds(sl.ElapsedS ?? 0), sl.PromptTokens ?? 0);
                    if (g.Level == GuessLevel.Unknown && _owners.TryGetValue(sl.Slot, out var own2))
                        attrib = new SlotAttrib("unknown", "", null, "unknown now - " + OwnerNote(own2));
                    else
                        attrib = GuessAttrib(g);
                    if (g.Name != null && g.Level != GuessLevel.Unknown)
                    {
                        claims.Add((slots.Count, sl.Slot, g.Name, g.Level == GuessLevel.Confident ? 2 : 1));
                        _owners[sl.Slot] = new SlotOwner(sl.Slot, g.Name, g.Level, DateTime.Now);
                    }
                }
            }

            slots.Add(new GatewaySlot(
                Title: "slot " + sl.Slot,
                Busy: isBusy,
                State: state,
                Tone: tone,
                TokS: tokS,
                SpeedPct: speedPct,
                PromptTokens: isBusy ? sl.PromptTokens : null,
                Generated: isBusy ? sl.Generated : null,
                ElapsedS: isBusy ? sl.ElapsedS : null,
                HeldTokens: isBusy ? null : sl.HeldTokens ?? 0,
                KvPct: kvPct,
                Attrib: attrib));
        }

        // strata sometimes counts a request outside its slot table: every slot row says idle while
        // the engine decodes. That request still deserves a card, built from the top-level live fields.
        if (live != null && (live.Running ?? 0) > 0 && !anyBusy)
        {
            var g = attributor.ForStart(nowSrv - TimeSpan.FromSeconds(live.ElapsedS ?? 0), live.PromptTokens ?? 0);
            var reused = live.Reused ?? 0;

            // Reused tokens can still name the slot whose cache is in use, even without a slot row.
            string? kvOwner = null;
            if (reused > 1000)
            {
                var names = _heldOf
                    .Where(kv => kv.Value >= reused * 0.98 && _owners.ContainsKey(kv.Key))
                    .Select(kv => _owners[kv.Key].Name).Distinct().ToList();
                if (names.Count == 1) kvOwner = names[0];
            }

            var attrib = kvOwner != null
                ? new SlotAttrib("confident", kvOwner, null, $"reuses {Fmt(reused)} tok of its cached session")
                : GuessAttrib(g);

            slots.Add(new GatewaySlot(
                Title: "outside the slot table",
                Busy: true,
                State: live.State ?? "?",
                Tone: "warn",
                TokS: live.TokS ?? 0,
                SpeedPct: Math.Clamp((live.TokS ?? 0) * 100.0 / scaleTok, 2, 100),
                PromptTokens: live.PromptTokens,
                Generated: live.Generated,
                ElapsedS: live.ElapsedS,
                HeldTokens: null,
                KvPct: 0,
                Attrib: attrib));

            if (kvOwner != null) claims.Add((slots.Count - 1, -1, kvOwner, 3));
            else if (g.Name != null && g.Level != GuessLevel.Unknown)
                claims.Add((slots.Count - 1, -1, g.Name, g.Level == GuessLevel.Confident ? 2 : 1));
        }

        // A client with N open sockets cannot be shown on more than N slot cards at once. The live
        // claims compete first, strictly: no sockets means no cards, not one free card as a hedge
        // against a miscount. The name remembered on an idle card is not a live claim - it only
        // survives while at least one socket of the client is free.
        foreach (var grp in claims.GroupBy(c => c.Name))
        {
            var sockets = attributor.SocketsFor(grp.Key);
            var active = grp.Where(c => c.Strength > 0).OrderByDescending(c => c.Strength).ToList();
            var memory = grp.Where(c => c.Strength == 0).ToList();

            if (active.Count > sockets)
            {
                var kept = string.Join(", ", active.Take(sockets).Where(k => k.Slot >= 0).Select(k => "slot " + k.Slot));
                var why = sockets == 0 ? "no open socket" : $"{sockets} open socket{(sockets == 1 ? "" : "s")}";
                foreach (var c in active.Skip(sockets))
                {
                    slots[c.Index] = slots[c.Index] with
                    {
                        Attrib = new SlotAttrib("not", c.Name, null,
                            why + (kept.Length > 0 ? " already on " + kept : "")),
                    };
                    if (c.Slot >= 0) _owners.Remove(c.Slot);
                }
            }

            // While every socket of this client is busy with an active claim, its remembered name must
            // not also sit on the idle cards; the memory itself is kept for later. Counting claims
            // counts slots: every slot contributes at most one claim for a client.
            if (memory.Count > 0 && active.Count >= sockets)
                foreach (var c in memory)
                    slots[c.Index] = slots[c.Index] with { Attrib = null };
        }

        return slots;
    }

    // ---- HAProxy queues: what waits in front of the engine ----
    // One row per backend, built from its rows: the queue itself (qcur/qmax) is counted on the
    // BACKEND row, while the real capacity is the SERVER row's maxconn - reading the queue from
    // the server row would always say zero. The qmax counter belongs to the running worker and
    // starts again at every reload, so the page calls it "since reload"; what the day really did
    // is counted from the request log ("Gateway today"), which no reload can clear.
    private static List<GatewayQueue> BuildQueues(string stat)
    {
        var rows = new List<GatewayQueue>();
        var raw = stat.Split('\n');
        var hdrIdx = Array.FindIndex(raw, l => l.StartsWith("# pxname"));
        if (hdrIdx < 0) return rows;

        var fields = raw[hdrIdx].TrimStart('#', ' ').Split(',');
        var idx = new Dictionary<string, int>();
        for (var i = 0; i < fields.Length; i++) idx[fields[i]] = i;

        var byBackend = new Dictionary<string, (int Wait, int Deep, int RunSum, int LimSum, bool HasServer, int BeRun, int BeLimit)>();
        foreach (var row in raw.Skip(hdrIdx + 1))
        {
            if (!row.StartsWith("gateway")) continue;
            var f = row.Split(',');
            string Get(string key) => idx.TryGetValue(key, out var i) && i < f.Length ? f[i] : "";
            var sv = Get("svname");
            if (sv == "FRONTEND") continue;   // a frontend's counters say nothing about the backend behind it
            var px = f[0];
            byBackend.TryGetValue(px, out var b);
            if (sv == "BACKEND")
                b = (Num(Get("qcur")), Math.Max(b.Deep, Num(Get("qmax"))), b.RunSum, b.LimSum, b.HasServer,
                     Num(Get("scur")), Num(Get("slim")));
            else // a SERVER row: the capacity that admits, and its own queue
                b = (b.Wait, Math.Max(b.Deep, Num(Get("qmax"))), b.RunSum + Num(Get("scur")),
                     b.LimSum + Num(Get("slim")), true, b.BeRun, b.BeLimit);
            byBackend[px] = b;
        }

        foreach (var (px, b) in byBackend)
            rows.Add(new GatewayQueue(
                Name: px,
                Running: b.HasServer ? b.RunSum : b.BeRun,
                Limit: b.HasServer ? b.LimSum : b.BeLimit,
                Waiting: b.Wait,
                Deepest: b.Deep));
        return rows;
    }

    private static List<GatewayService> BuildServices(Snapshot s) =>
        s.Svc is null ? new List<GatewayService>() :
        new[]
        {
            ("haproxy", s.Svc.Haproxy), ("strata", s.Svc.Strata),
            ("monitor", s.Svc.Monitor), ("litellm", s.Svc.Litellm),
        }
        .Select(x => new GatewayService(x.Item1, x.Item2, x.Item2 is "active" or "running"))
        .ToList();

    // One muted line with the monitor's own counters, from the last load-*.csv line.
    private static string? BuildMonitorLine(string loadCsv)
    {
        var f = loadCsv.Split(',');
        if (f.Length <= 16) return null;
        return $"monitor {f[0]}  in_flight={f[3]}  serving={f[5]}  ram_free={f[16].Trim()} GiB";
    }

    private static GatewayMemory? BuildMemory(MemDto? mem)
    {
        if (mem is null) return null;
        var used = Math.Max(0, mem.RamTotal - mem.RamAvail);
        return new GatewayMemory(used, mem.RamTotal, mem.RamAvail, mem.SwapUsed, mem.SwapTotal);
    }

    // The machine's own number, passed through as it is: a snapshot script that does not sample
    // the CPU answers without the field, and then the page hides the row.
    private static GatewayCpu? BuildCpu(CpuDto? cpu) =>
        cpu?.UsagePct is double pct ? new GatewayCpu(pct) : null;

    // ---- the GPUs on the server ----
    // The driver's own numbers, passed through as they are: a card that does not report one of
    // them (temperature, power) leaves that value null, and the page draws only what arrived.
    // An older snapshot script answers without the field at all, and then the list stays empty.
    private static List<GatewayGpu> BuildGpus(List<GpuDto>? gpus) =>
        (gpus ?? new List<GpuDto>())
            .Select(g => new GatewayGpu(
                Index: g.Index,
                Name: string.IsNullOrWhiteSpace(g.Name) ? "gpu" : g.Name.Trim(),
                UtilPct: g.UtilPct,
                MemUsedMiB: g.MemUsedMiB,
                MemTotalMiB: g.MemTotalMiB,
                TempC: g.TempC,
                PowerW: g.PowerW))
            .ToList();

    private static List<GatewayClient> BuildClients(List<string> conns, Attributor attributor)
    {
        var rows = new List<GatewayClient>();
        foreach (var ln in conns)
        {
            var p = ln.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2) continue;
            rows.Add(new GatewayClient(attributor.Name(p[1]), p[1], int.TryParse(p[0], out var c) ? c : 1));
        }
        return rows;
    }

    // Requests per client inside the traffic window, from the monitor's per-minute CSV.
    private static List<GatewayTraffic> BuildTraffic(List<string> clientsCsv, DateTimeOffset nowSrv, Attributor attributor, int minutes)
    {
        var cut = nowSrv.DateTime - TimeSpan.FromMinutes(minutes);
        var per = new Dictionary<string, (int N, DateTime Last)>();
        foreach (var ln in clientsCsv)
        {
            var p = ln.Split(',');
            if (p.Length < 3 || p[0] == "minute") continue;
            if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) continue;
            if (t < cut) continue;
            per.TryGetValue(p[1], out var cur);
            per[p[1]] = (cur.N + 1, t > cur.Last ? t : cur.Last);
        }
        return per
            .OrderByDescending(kv => kv.Value.N)
            .Select(kv => new GatewayTraffic(attributor.Name(kv.Key), kv.Key, kv.Value.N, kv.Value.Last.ToString("HH:mm")))
            .ToList();
    }

    // What the gateway itself did today: how many requests, and how many were held by a cap.
    private static GatewayTotals BuildTotals(Snapshot s)
    {
        long held = 0;
        var maxq = 0;
        foreach (var ln in s.Hap)
        {
            var m = QueueHeld.Match(ln);
            if (m.Success && int.TryParse(m.Groups[1].Value, out var q) && q > 0)
            {
                held++;
                if (q > maxq) maxq = q;
            }
        }
        return new GatewayTotals(s.Hap.Count, held, maxq);
    }

    private void AddHistory(DateTimeOffset nowSrv, double tokS)
    {
        _history.Add(new GatewayPoint(nowSrv.LocalDateTime.ToString("HH:mm:ss"), tokS));
        if (_history.Count > HistoryMax) _history.RemoveAt(0);
    }

    private static SlotAttrib GuessAttrib(Guess g) => g.Level switch
    {
        GuessLevel.Confident => new SlotAttrib("confident", g.Name ?? "", null,
            g.BySize ? "confident: only their request size fits the timing" : "confident"),
        GuessLevel.Guess => new SlotAttrib("guess", g.Name ?? "", g.Alt, "guess"),
        GuessLevel.Weak => new SlotAttrib("weak", g.Name ?? "", null,
            $"weak: its last request ended {g.GapS} s before the slot started"),
        _ => new SlotAttrib("unknown", "", null,
            "no request ended near this start; looks like a first turn of a new conversation - it will be attributed from its next turn"),
    };

    private static string OwnerNote(SlotOwner o) =>
        $"last user, {o.Level.ToString().ToLowerInvariant()} - {o.At:HH:mm}";

    /// <summary>The badge key the page colours: confident, guess, weak, unknown, not.</summary>
    private static string LevelKey(GuessLevel level) => level.ToString().ToLowerInvariant();

    private static int Num(string s) => int.TryParse(s, out var v) ? v : 0;

    private static string Fmt(double v) => v.ToString("N0", CultureInfo.InvariantCulture);
}
