using System.Globalization;
using System.Text.RegularExpressions;
using Smoke.AiGateway.Models;

namespace Smoke.AiGateway.Services;

/// <summary>One client guessed for a slot, with how sure the guess is.</summary>
public sealed record Guess(GuessLevel Level, string? Name, string? Alt, int GapS);

/// <summary>
/// Which client a running slot belongs to. The engine does not tag its slots, so this is the same
/// two-tier join the shell script uses: the client whose last finished request ended just as the
/// slot started, and only clients with a socket open right now. Tier 2 covers the first turn after
/// an idle gap. Nothing here is certain, so every result carries its level.
/// </summary>
public sealed class Attributor
{
    private static readonly Regex HapLine =
        new(@"^(\S+) \S+ haproxy\[\d+\]: ([0-9.]+):\d+\|[^|]*\|.*\|tot (\d+) ms\|st \d+\|", RegexOptions.Compiled);
    private static readonly Regex IpRe = new(@"^\d+\.\d+\.\d+\.\d+$", RegexOptions.Compiled);

    private readonly List<(DateTimeOffset End, string Ip)> _reqs = new();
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
            _reqs.Add((t, m.Groups[2].Value));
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

    /// <summary>The client that most likely started the slot at <paramref name="ts"/>.</summary>
    public Guess ForStart(DateTimeOffset ts)
    {
        var cand = new Dictionary<string, (int Sc, double Gap)>();
        void Pass(double lo, double hi, bool tier1)
        {
            foreach (var (end, ip) in _reqs)
            {
                if (!_conns.Contains(ip)) continue;
                var gap = (ts - end).TotalSeconds;
                if (gap < lo || gap > hi) continue;
                var sc = tier1
                    ? ((gap >= 0 && gap <= 20) ? 3 : 1) + (ActiveRecently(ip) ? 1 : 0)
                    : (ActiveRecently(ip) ? 2 : 1);
                if (!cand.TryGetValue(ip, out var cur) || sc > cur.Sc) cand[ip] = (sc, gap);
            }
        }
        Pass(-5, 30, true);
        var weak = cand.Count == 0;
        if (weak) Pass(-30, 300, false);
        if (cand.Count == 0) return new Guess(GuessLevel.Unknown, null, null, 0);

        var top = cand.OrderByDescending(kv => kv.Value.Sc).ThenBy(kv => Math.Abs(kv.Value.Gap)).ToList();
        var (ip, (sc, gap)) = top[0];
        var alt = top.Count > 1 ? top[1].Key : null;
        var altName = alt == null ? null : Name(alt);
        var level = !weak && sc >= 4 && (alt == null || sc - top[1].Value.Sc >= 3)
            ? GuessLevel.Confident
            : (weak ? GuessLevel.Weak : GuessLevel.Guess);
        return new Guess(level, Name(ip), altName, (int)gap);
    }
}
