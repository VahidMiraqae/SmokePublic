using System.Net;
using System.Text.Json;
using AShort.Data;

namespace AShort.Web;

/// <summary>
/// Which sections the AShort port (5253) shares on the LAN. The user picks the allowlist on the LAN access page.
/// LAN visitors need no token; they can only reach what this allowlist covers.
/// </summary>
public static class LanAccess
{
    public const string StoreKey = "ashort.lan";

    /// <summary>Every section that can be shared.</summary>
    public static readonly string[] Sections =
    {
        "home", "timetracker", "usage", "todos", "notes", "clipboard", "snippets", "clocks", "shortcuts",
        "hoster", "git", "jira", "turns", "http", "json", "tools", "vault", "engineering", "gears", "meriam",
        "service", "env", "ports", "notifications", "backup", "share", "trash", "smtp", "toast",
    };

    // API route prefixes per section. Sections without an entry (home, todos, snippets, clocks, usage, tools,
    // gears, engineering, meriam) use only the generic /api/data keys or no API at all.
    private static readonly (string Prefix, string Section)[] ApiPrefixes =
    {
        ("/api/timetracker", "timetracker"),
        ("/api/notes", "notes"),
        ("/api/clipboard", "clipboard"),
        ("/api/shortcuts", "shortcuts"),
        ("/api/hoster", "hoster"),
        ("/api/git", "git"),
        ("/api/jira", "jira"),
        ("/api/turns", "turns"),
        ("/api/http", "http"),
        ("/api/json", "json"),
        ("/api/vault", "vault"),
        ("/api/env", "env"),
        ("/api/ports", "ports"),
        ("/api/processes", "ports"),
        ("/api/notifications", "notifications"),
        ("/api/backup", "backup"),
        ("/api/share", "share"),
        ("/api/trash", "trash"),
        ("/api/smtp", "smtp"),
        ("/api/toast", "toast"),
        ("/api/service", "service"),
    };

    // /api/data/{key} keys per section. A key ending in "." matches any key starting with it.
    private static readonly (string Key, string Section)[] DataKeys =
    {
        ("ashort.usage", "usage"),
        ("ashort.todos", "todos"),
        ("ashort.snippets", "snippets"),
        ("ashort.timers", "timetracker"),
        ("ashort.topbar.shortcuts", "shortcuts"),
        ("ashort.http.", "http"),
        ("ashort.smtp.", "smtp"),
        ("ashort.gear.", "gears"),
        ("ashort.clocks.", "clocks"),
        ("ashort.stopwatches", "clocks"),
    };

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
