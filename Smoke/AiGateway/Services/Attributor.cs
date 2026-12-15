using System.Globalization;
using System.Text.RegularExpressions;
using Smoke.AiGateway.Models;

namespace Smoke.AiGateway.Services;

/// <summary>One client guessed for a slot, with how sure the guess is. <paramref name="BySize"/> says
/// the request sizes, not just the timing, settled it.</summary>
public sealed record Guess(GuessLevel Level, string? Name, string? Alt, int GapS, bool BySize = false);

/// <summary>
/// Which client a running slot belongs to. The engine does not tag its slots, so this is the same
/// two-tier join the shell script uses: the client whose last finished request ended just as the
/// slot started, and only clients with a socket open right now. Tier 2 covers the first turn after
/// an idle gap. When more than one client fits the timing, the sizes can settle it: the request
/// that started a slot is still running and unlogged, but the turn of the same conversation that
/// just finished is logged with its body size, and that size tracks the slot's prompt tokens.
/// Nothing here is certain, so every result carries its level.
/// </summary>
public sealed class Attributor
{
    private static readonly Regex HapLine =
        new(@"^(\S+) \S+ haproxy\[\d+\]: ([0-9.]+):\d+\|[^|]*\|.*\|tot (\d+) ms\|st \d+\|(?:bytes (\d+)\|)?", RegexOptions.Compiled);
    private static readonly Regex IpRe = new(@"^\d+\.\d+\.\d+\.\d+$", RegexOptions.Compiled);

    // Bytes per prompt token for these chat requests: UTF-8 JSON, mixed Persian and English,
    // measured over the shared log at roughly 3-4. The request that fits a slot's prompt is the
    // previous turn of the same conversation, which is a bit smaller than the current prompt
    // (it has grown by the answer and the new text) - so the band runs from half to double.
    private const double BytesPerTok = 3.5;
    private const double SizeLow = 0.5, SizeHigh = 2.0;
    // A size outside one over three in either direction cannot be that conversation at all.
    private const double FarLow = 1.0 / 3.0, FarHigh = 3.0;

    private readonly List<(DateTimeOffset End, string Ip, int Bytes)> _reqs = new();
    private readonly HashSet<string> _conns = new();
    private readonly Dictionary<string, int> _connCount = new();
    private readonly Dictionary<string, string> _names = new();
    private readonly DateTimeOffset _now;

    public DateTimeOffset ServerNow => _now;

    public Attributor(Snapshot s)
    {
        _now = DateTimeOffset.TryParse(s.ServerNow, CultureInfo.InvariantCulture, DateTimeStyles.None, out var n)
            ? n : DateTimeOffset.Now;
        foreach (var ln in s.Map)
        {
            var p = ln.Split('|');
            if (p.Length > 1 && p[0].Trim().Length > 0) _names[p[0].Trim()] = p[1].Trim();
        }
        foreach (var ln in s.Conns)
        {
            var p = ln.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length >= 2 && IpRe.IsMatch(p[1]))
            {
                _conns.Add(p[1]);
                _connCount[p[1]] = int.TryParse(p[0], out var c) ? c : 1;
            }
        }
        foreach (var ln in s.Hap)
        {
            var m = HapLine.Match(ln);
            if (!m.Success) continue;
            if (!DateTimeOffset.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) continue;
            var bytes = int.TryParse(m.Groups[4].Value, out var b) ? b : 0;
            _reqs.Add((t, m.Groups[2].Value, bytes));
        }
    }

    public string Name(string ip) => _names.TryGetValue(ip, out var n) ? n : ip;

    /// <summary>How many sockets this client holds open right now, which is the most slots it can use at once.</summary>
    public int SocketsFor(string name)
    {
        var n = 0;
        foreach (var (ip, cnt) in _connCount)
            if (Name(ip) == name) n += cnt;
        return n;
    }

    private bool ActiveRecently(string ip)
    {
        foreach (var r in _reqs)
            if (r.Ip == ip && r.End <= _now && _now - r.End <= TimeSpan.FromSeconds(120)) return true;
        return false;
    }

    /// <summary>
    /// The client that most likely started the slot at <paramref name="ts"/>. When the slot's prompt
    /// token count is known, request size joins timing as a signal: a candidate whose recent request
    /// size fits that prompt is almost certainly the conversation that continued; a candidate whose
    /// sizes are off by more than a factor of three cannot be it. When no prompt size is given, or
    /// the log carries no sizes, the timing rules alone decide, exactly as before.
    /// </summary>
    public Guess ForStart(DateTimeOffset ts, double promptTokens = 0)
    {
        var estBytes = promptTokens > 0 ? promptTokens * BytesPerTok : 0.0;
        var cand = new Dictionary<string, (int Sc, double Gap, bool SizeOk, bool SizeFar)>();
        void Pass(double lo, double hi, bool tier1)
        {
            foreach (var (end, ip, bytes) in _reqs)
            {
                if (!_conns.Contains(ip)) continue;
                var gap = (ts - end).TotalSeconds;
                if (gap < lo || gap > hi) continue;
                var sc = tier1
                    ? ((gap >= 0 && gap <= 20) ? 3 : 1) + (ActiveRecently(ip) ? 1 : 0)
                    : (ActiveRecently(ip) ? 2 : 1);
                var fits = estBytes > 0 && bytes > 0;
                var near = fits && bytes >= estBytes * SizeLow && bytes <= estBytes * SizeHigh;
                var far = fits && (bytes < estBytes * FarLow || bytes > estBytes * FarHigh);
                if (!cand.TryGetValue(ip, out var cur)) cur = (0, gap, false, true);
                cand[ip] = (
                    Math.Max(cur.Sc, sc),
                    Math.Abs(gap) < Math.Abs(cur.Gap) ? gap : cur.Gap,
                    cur.SizeOk || near,
                    // far only while no request of this candidate has fit yet
                    cur.SizeOk ? false : (cur.SizeFar && far));
            }
        }
        Pass(-5, 30, true);
        var weak = cand.Count == 0;
        if (weak) Pass(-30, 300, false);
        if (cand.Count == 0) return new Guess(GuessLevel.Unknown, null, null, 0);

        // The size signal only speaks when timing left more than one candidate standing: a lone
        // candidate that finished exactly at the start is already named on timing alone.
        if (estBytes > 0 && cand.Count > 1)
            foreach (var who in cand.Keys.ToList())
            {
                var c = cand[who];
                if (c.SizeOk) cand[who] = (c.Sc + 3, c.Gap, true, false);
                else if (c.SizeFar) cand[who] = (c.Sc - 1, c.Gap, false, true);
            }

        var top = cand.OrderByDescending(kv => kv.Value.Sc).ThenBy(kv => Math.Abs(kv.Value.Gap)).ToList();
        var (ip, (sc, gap, sizeOk, sizeFar)) = top[0];
        var alt = top.Count > 1 ? top[1].Key : null;
        var altName = alt == null ? null : Name(alt);
        var bySize = estBytes > 0 && sizeOk && !sizeFar && cand.Count > 1 &&
                     (alt == null || !cand[alt].SizeOk) && sc - (alt == null ? 0 : top[1].Value.Sc) >= 3;
        var level = !weak && sc >= 4 && (alt == null || sc - top[1].Value.Sc >= 3)
            ? GuessLevel.Confident
            : (weak ? GuessLevel.Weak : GuessLevel.Guess);
        return new Guess(level, Name(ip), altName, (int)gap, bySize);
    }
}
