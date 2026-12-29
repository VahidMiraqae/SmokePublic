using System.Net;
using System.Text.Json;
using Smoke.Data;

namespace Smoke.Web;

/// <summary>
/// Which sections the Smoke port (5253) shares on the LAN. The user picks the allowlist in Settings, LAN access.
/// LAN visitors need no token; they can only reach what this allowlist covers.
/// </summary>
public static partial class LanAccess
{
    public const string StoreKey = "smoke.lan";

    /// <summary>Every section that can be shared. Built in the static constructor.</summary>
    public static readonly string[] Sections;

    // Smoke-only sections, keys and API prefixes are added by AddSmokeOnlySections (LanAccess.SmokeOnly.cs).
    // SmokePublic has no implementation, so the call is removed there.
    static partial void AddSmokeOnlySections(
        List<string> sections,
        List<(string Key, string Section)> dataKeys,
        List<(string Prefix, string Section)> apiPrefixes);

    // API route prefixes per section. Sections without an entry (home, todos, snippets, clocks, usage, tools)
    // use only the generic /api/data keys or no API at all. Built in the static constructor.
    private static readonly (string Prefix, string Section)[] ApiPrefixes;

    // /api/data/{key} keys per section. A key ending in "." matches any key starting with it.
    private static readonly (string Key, string Section)[] DataKeys;

    static LanAccess()
    {
        var sections = new List<string>
        {
            "home", "timetracker", "usage", "todos", "notes", "clipboard", "snippets", "clocks", "shortcuts",
            "hoster", "git", "jira", "gitlab", "turns", "http", "json", "tools", "vault",
            "service", "env", "ports", "notifications", "backup", "share", "trash", "smtp", "toast", "disk",
            "gateway",
        };
        var dataKeys = new List<(string Key, string Section)>
        {
            ("smoke.usage", "usage"),
            ("smoke.todos", "todos"),
            ("smoke.snippets", "snippets"),
            ("smoke.timers", "timetracker"),
            ("smoke.topbar.shortcuts", "shortcuts"),
            ("smoke.http.", "http"),
            ("smoke.smtp.", "smtp"),
            ("smoke.clocks.", "clocks"),
            ("smoke.stopwatches", "clocks"),
        };
        var apiPrefixes = new List<(string Prefix, string Section)>
        {
            ("/api/timetracker", "timetracker"),
            ("/api/notes", "notes"),
            ("/api/clipboard", "clipboard"),
            ("/api/shortcuts", "shortcuts"),
            ("/api/hoster", "hoster"),
            ("/api/git", "git"),
            ("/api/jira", "jira"),
            ("/api/gitlab", "gitlab"),
            ("/api/turns", "turns"),
            ("/api/http", "http"),
            ("/api/json", "json"),
            ("/api/vault", "vault"),
            ("/api/env", "env"),
            ("/api/ports", "ports"),
            ("/api/processes", "ports"),
            ("/api/storage", "disk"),
            ("/api/notifications", "notifications"),
            ("/api/backup", "backup"),
            ("/api/share", "share"),
            ("/api/trash", "trash"),
            ("/api/smtp", "smtp"),
            ("/api/toast", "toast"),
            ("/api/ai-gateway", "gateway"),
        };
        AddSmokeOnlySections(sections, dataKeys, apiPrefixes);
        Sections = sections.ToArray();
        DataKeys = dataKeys.ToArray();
        ApiPrefixes = apiPrefixes.ToArray();
    }

    /// <summary>The sections the user has shared. Unknown saved keys are ignored; a missing value shares nothing.</summary>
    public static IReadOnlyList<string> Allowed()
    {
        var (value, _) = KvStore.Get(StoreKey);
        var list = new List<string>();
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("sections", out var items) || items.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var item in items.EnumerateArray())
        {
            var name = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            if (name is not null && Sections.Contains(name) && !list.Contains(name)) list.Add(name);
        }
        return list;
    }

    /// <summary>True when a LAN visitor may request this path, given the saved allowlist.</summary>
    public static bool IsAllowed(string path) => IsAllowed(path, Allowed());

    /// <summary>Pure check used by <see cref="IsAllowed(string)"/> and the tests.</summary>
    public static bool IsAllowed(string path, IReadOnlyCollection<string> allowed)
    {
        // SPA files, static assets and index.html.
        if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) return true;

        // LAN nav needs this to know what to show. Anything else not listed below, including /api/usage/report, is denied.
        if (Matches(path, "/api/lan/allowed")) return true;

        // Running a shortcut starts a program on this PC with a value the caller supplies, so it stays behind the
        // token even when the shortcuts section is shared: a LAN visitor may look at the list, not launch from it.
        if (Matches(path, "/api/shortcuts") && path.EndsWith("/run", StringComparison.OrdinalIgnoreCase)) return false;

        const string dataPrefix = "/api/data/";
        if (path.StartsWith(dataPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var key = path.Substring(dataPrefix.Length);
            if (key.Length == 0 || key.Contains('/')) return false;
            foreach (var (dataKey, section) in DataKeys)
            {
                var matches = dataKey.EndsWith('.')
                    ? key.StartsWith(dataKey, StringComparison.OrdinalIgnoreCase)
                    : key.Equals(dataKey, StringComparison.OrdinalIgnoreCase);
                if (matches) return allowed.Contains(section);
            }
            return false;
        }

        foreach (var (prefix, section) in ApiPrefixes)
        {
            if (Matches(path, prefix)) return allowed.Contains(section);
        }
        return false;
    }

    /// <summary>Loopback check, as used by the middleware. A missing address counts as loopback.</summary>
    public static bool IsLoopback(IPAddress? ip) => ip is null || IPAddress.IsLoopback(ip);

    // Case-insensitive match on the whole prefix at a segment boundary: "/api/git" matches "/api/git/x", not "/api/gitx".
    private static bool Matches(string path, string prefix) =>
        path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
}
