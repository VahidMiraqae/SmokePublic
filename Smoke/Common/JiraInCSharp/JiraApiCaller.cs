using Smoke.Common;
using Smoke.Common.JiraInCSharp.ApiObjects;
using Smoke.Common.JiraInCSharp.ApiReqRes;
using System.Net.Http;
using System.Net.Mime;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Smoke.Common.JiraInCSharp;

/// <summary>A Jira status: display name plus its category. Key is the locale-stable
/// identifier ("new", "indeterminate", "done"); Name is the localised label.</summary>
public sealed record JiraStatusInfo(string Name, string Key);

/// <summary>A custom field: stable id (customfield_NNNNN), display name, and the
/// normalised schema type used to pick a renderer.</summary>
public sealed record JiraFieldInfo(string Id, string Name, string Type);

public class JiraApiCaller
{
    public JiraApiCaller(string baseUrl, string username, string password)
    {
        Username = username;
        Password = password;
        _auth = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
        BaseUrl = baseUrl;
    }

    public string Username { get; set; }
    public string Password { get; set; }
    // Myself is read once at login, so a password change or revoked token later in
    // the session would leave IsOk true. Any 401/403 flips this and ends the session.
    public bool AuthRejected { get; private set; }
    public bool IsOk => (Myself?.IsOk ?? false) && !string.IsNullOrEmpty(Myself?.Name) && !AuthRejected;
    public MyselfResponse? Myself { get; private set; }
    public static async Task<JiraApiCaller> Create(string baseUrl, string username, string password)
    {
        var jiraApiCaller = new JiraApiCaller(baseUrl, username, password);
        jiraApiCaller.Myself = await jiraApiCaller.Call(a => a.MySelf, new MyselfRequest() { ExpandApplicationRoles = true, ExpandGroups = true });
        return jiraApiCaller;
    }

    private static JiraApiRepository _repo = new();
    // One client for the process: a new HttpClient per call exhausts sockets and drops connection reuse.
    // The timeout bounds every request, so a stalled Jira cannot hold a refresh (and any refresh waiting on it) forever.
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private string _auth;
    public string BaseUrl { get; }

    /// <summary>Every status defined on the instance, with its name and category.
    /// Used once per host to seed the colour palette.</summary>
    public async Task<List<JiraStatusInfo>> GetStatusesAsync()
    {
        var result = new List<JiraStatusInfo>();
        var res = await SendAsync(HttpMethod.Get, $"{BaseUrl}/rest/api/2/status");
        if (!res.IsSuccessStatusCode) return result;

        var json = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;

        foreach (var s in doc.RootElement.EnumerateArray())
        {
            var name = s.TryGetProperty("name", out var n) ? n.GetString() : null;
            if (string.IsNullOrWhiteSpace(name)) continue;
            // The key ("new"/"indeterminate"/"done") is locale-stable; the name is
            // translated on non-English instances, so it cannot drive colour defaults.
            var key = s.TryGetProperty("statusCategory", out var c) && c.TryGetProperty("key", out var ck)
                ? ck.GetString() ?? string.Empty
                : string.Empty;
            result.Add(new JiraStatusInfo(name!, key));
        }

        return result;
    }

    /// <summary>Every priority defined on the instance. Used once per host to seed
    /// the colour palette.</summary>
    public async Task<List<string>> GetPrioritiesAsync()
    {
        var result = new List<string>();
        var res = await SendAsync(HttpMethod.Get, $"{BaseUrl}/rest/api/2/priority");
        if (!res.IsSuccessStatusCode) return result;

        var json = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;

        foreach (var p in doc.RootElement.EnumerateArray())
        {
            var name = p.TryGetProperty("name", out var n) ? n.GetString() : null;
            if (!string.IsNullOrWhiteSpace(name)) result.Add(name!);
        }

        return result;
    }

    /// <summary>Every custom field on the instance, with its display name and the
    /// JSON schema type Jira reports ("user", "array", "date", "number", "string").
    /// Used to build columns for instance-specific fields without naming them in code.</summary>
    public async Task<List<JiraFieldInfo>> GetFieldsAsync()
    {
        var result = new List<JiraFieldInfo>();
        var res = await SendAsync(HttpMethod.Get, $"{BaseUrl}/rest/api/2/field");
        if (!res.IsSuccessStatusCode) return result;

        var json = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;

        foreach (var f in doc.RootElement.EnumerateArray())
        {
            var id = f.TryGetProperty("id", out var i) ? i.GetString() : null;
            var name = f.TryGetProperty("name", out var n) ? n.GetString() : null;
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name)) continue;

            // Only custom fields are offered as columns; the built-ins are handled explicitly.
            if (!id!.StartsWith("customfield_", StringComparison.OrdinalIgnoreCase)) continue;

            var type = string.Empty;
            if (f.TryGetProperty("schema", out var schema))
            {
                if (schema.TryGetProperty("type", out var t)) type = t.GetString() ?? string.Empty;

                // A user picker's schema type is "user"; a multi-user picker reports
                // "array" with items = "user", which is what the renderer keys on.
                if (type == "array" && schema.TryGetProperty("items", out var items)
                    && items.TryGetProperty("type", out var it) && it.GetString() == "user")
                {
                    type = "userarray";
                }
            }

            result.Add(new JiraFieldInfo(id!, name!, type));
        }

        return result;
    }

    // Avatar cache, per caller instance (so a new login or host never sees another host's bytes).
    // Only successful, non-empty responses are stored; failures are retried on the next request.
    private const int AvatarCacheMaxEntries = 200;
    private const long AvatarCacheMaxTotalBytes = 32L * 1024 * 1024;
    private const int AvatarCacheMaxEntryBytes = 512 * 1024;
    private static readonly TimeSpan AvatarCacheTtl = TimeSpan.FromHours(1);
    private sealed record CachedBinary(byte[] Bytes, string ContentType, DateTime ExpiresUtc);
    private readonly Dictionary<string, CachedBinary> _avatarCache = new();
    private readonly object _avatarCacheLock = new();
    private long _avatarCacheBytes;

    /// <summary>Fetches an instance URL with the stored credentials and returns the raw
    /// bytes plus content type. Used to proxy avatars, which a browser cannot
    /// authenticate for on a private instance. Results are cached by URL for a short TTL.</summary>
    public async Task<(byte[] Bytes, string ContentType)> GetBinaryAsync(string url)
    {
        lock (_avatarCacheLock)
        {
            if (_avatarCache.TryGetValue(url, out var hit) && hit.ExpiresUtc > DateTime.UtcNow)
                return (hit.Bytes, hit.ContentType);
        }

        var res = await SendAsync(HttpMethod.Get, url, acceptJson: false);
        if (!res.IsSuccessStatusCode) return (Array.Empty<byte>(), string.Empty);

        var bytes = await res.Content.ReadAsByteArrayAsync();
        var contentType = res.Content.Headers.ContentType?.MediaType ?? "image/png";
        StoreAvatar(url, bytes, contentType);
        return (bytes, contentType);
    }

    private void StoreAvatar(string url, byte[] bytes, string contentType)
    {
        if (bytes.Length == 0 || bytes.Length > AvatarCacheMaxEntryBytes) return;

        lock (_avatarCacheLock)
        {
            RemoveAvatar(url);
            var now = DateTime.UtcNow;

            if (_avatarCache.Count >= AvatarCacheMaxEntries || _avatarCacheBytes + bytes.Length > AvatarCacheMaxTotalBytes)
            {
                // Drop expired entries first, then the oldest (fixed TTL, so earliest expiry = oldest).
                foreach (var key in _avatarCache.Where(kv => kv.Value.ExpiresUtc <= now).Select(kv => kv.Key).ToList())
                    RemoveAvatar(key);

                while (_avatarCache.Count > 0 &&
                       (_avatarCache.Count >= AvatarCacheMaxEntries || _avatarCacheBytes + bytes.Length > AvatarCacheMaxTotalBytes))
                {
                    var oldest = _avatarCache.OrderBy(kv => kv.Value.ExpiresUtc).First().Key;
                    RemoveAvatar(oldest);
                }
            }

            _avatarCache[url] = new CachedBinary(bytes, contentType, now + AvatarCacheTtl);
            _avatarCacheBytes += bytes.Length;
        }
    }

    // Caller must hold _avatarCacheLock.
    private void RemoveAvatar(string url)
    {
        if (!_avatarCache.Remove(url, out var old)) return;
        _avatarCacheBytes -= old.Bytes.Length;
    }

    /// <summary>
    /// Posts a worklog entry to an issue. Unlike <see cref="Call"/> the URL is issue-scoped
    /// (issue/{key}/worklog), so it cannot go through the fixed-address repository. Jira requires
    /// the "started" timestamp in "yyyy-MM-ddTHH:mm:ss.fff+0000" form.
    /// </summary>
    public async Task<WorklogResponse> AddWorklogAsync(string issueKey, int timeSpentSeconds, string comment, DateTime started)
    {
        var body = new AddWorklogRequest
        {
            Comment = comment,
            TimeSpentSeconds = timeSpentSeconds,
            // Jira's worklog "started" wants the offset WITHOUT a colon
            // (+0000, not +00:00). The zzz specifier emits the colon form,
            // which Jira rejects with a 500. The doc comment above already
            // documents the +0000 shape.
            Started = started.ToString("yyyy-MM-ddTHH:mm:ss.fff") + started.ToString("zzz").Replace(":", "")
        };

        var json = body.ToJson(new JsonSerializerOptions() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        var res = await SendAsync(HttpMethod.Post, $"{BaseUrl}/rest/api/2/issue/{issueKey}/worklog",
            new StringContent(json, Encoding.UTF8, MediaTypeNames.Application.Json));
        return await ReadAsync<WorklogResponse>(res);
    }

    /// <summary>One issue by its key, whoever it is assigned to. Null when it does not exist or this user may not see it.</summary>
    public async Task<JiraIssue?> GetIssueAsync(string issueKey, params string[] fields)
    {
        using var res = await SendAsync(HttpMethod.Get, $"{BaseUrl}/rest/api/2/issue/{Uri.EscapeDataString(issueKey)}?fields={string.Join(",", fields)}");
        if (res.StatusCode == System.Net.HttpStatusCode.Unauthorized) AuthRejected = true;
        if (!res.IsSuccessStatusCode) return null;
        return (await res.Content.ReadAsStringAsync()).FromJson<JiraIssue>(new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new CustomDateTimeConverter() } });
    }

    /// <summary>Adds a comment to an issue; returns why Jira refused it, or null when it was added.</summary>
    public async Task<string?> AddCommentAsync(string issueKey, string text)
    {
        using var res = await SendAsync(HttpMethod.Post, $"{BaseUrl}/rest/api/2/issue/{Uri.EscapeDataString(issueKey)}/comment",
            new StringContent(JsonSerializer.Serialize(new { body = text }), Encoding.UTF8, MediaTypeNames.Application.Json));
        // A 403 here means "no permission to comment", not a lost session, so it must not end the login.
        if (res.StatusCode == System.Net.HttpStatusCode.Forbidden) return "Jira does not let this user comment on the ticket.";
        var answer = await ReadAsync<JiraResponseBase>(res);
        return answer.IsOk ? null : answer.ErrorText();
    }

    /// <summary>
    /// Worklogs for an issue that started at or after <paramref name="since"/>.
    /// The worklog collection embedded in an issue (and in search results) is
    /// only the FIRST page, oldest first, ~20 entries. Today's entries on a busy
    /// issue therefore live on a later page and are invisible there. The
    /// dedicated endpoint supports a "startedAfter" filter, so this returns
    /// exactly the recent entries however many pages the issue has.
    /// <paramref name="complete"/> is false when a page failed or came back short of Total, so the
    /// returned list may be partial and the caller must not treat it as the full set.
    /// </summary>
    public async Task<(List<JiraWorklog> Worklogs, bool Complete)> GetWorklogsStartedAfterAsync(string issueKey, DateTime since)
    {
        const int pageSize = 500;
        const int maxPages = 40;

        var url = $"{BaseUrl}/rest/api/2/issue/{Uri.EscapeDataString(issueKey)}/worklog";
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new CustomDateTimeConverter() }
        };

        // The first page tells us the total and the page size the server actually honours.
        var first = await FetchWorklogPageAsync(url, 0, pageSize, options);
        if (first?.Worklogs is not { Length: > 0 } firstItems) return (new List<JiraWorklog>(), false);
        var size = firstItems.Length;

        // Recent entries sit on the last pages (Jira lists worklogs oldest first), so walk
        // backwards from the end and stop at the first page with nothing started since `since`.
        var newestFirst = new List<JiraWorklog[]>();
        var complete = false;
        for (var start = ((first.Total - 1) / size) * size; ; start -= size)
        {
            if (newestFirst.Count >= maxPages) break;

            var page = start == 0 ? firstItems : (await FetchWorklogPageAsync(url, start, size, options))?.Worklogs;
            if (page is not { Length: > 0 }) break;

            newestFirst.Add(page);
            if (start == 0 || !page.Any(w => w.Started >= since)) { complete = true; break; }
        }

        // Filter locally: the server-side startedAfter parameter is not
        // honoured by every Jira version (ours ignored it and returned all).
        // Oldest first, as before.
        var result = new List<JiraWorklog>();
        for (var i = newestFirst.Count - 1; i >= 0; i--)
            foreach (var w in newestFirst[i])
                if (w.Started >= since) result.Add(w);

        return (result, complete);
    }

    private async Task<WorklogField?> FetchWorklogPageAsync(string url, int startAt, int maxResults, JsonSerializerOptions options)
    {
        var res = await SendAsync(HttpMethod.Get, $"{url}?startAt={startAt}&maxResults={maxResults}");
        if (!res.IsSuccessStatusCode) return null;

        return await res.FromJsonToObject<WorklogField>(options: options);
    }


    /// <summary>Sends one authenticated request on the shared client. The caller reads the response.</summary>
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, HttpContent? content = null, bool acceptJson = true)
    {
        using var hreqm = new HttpRequestMessage(method, new Uri(url)) { Content = content };
        hreqm.Headers.Add("Authorization", $"Basic {_auth}");
        if (acceptJson) hreqm.Headers.Add("Accept", "application/json");
        return await _http.SendAsync(hreqm);
    }

    /// <summary>Turns a response into <typeparamref name="U"/> without throwing on a
    /// non-JSON or empty body (error pages), and records a lost session.</summary>
    private async Task<U> ReadAsync<U>(HttpResponseMessage res) where U : JiraResponseBase, new()
    {
        if (res.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            AuthRejected = true;

        var body = await res.Content.ReadAsStringAsync();
        U? result = null;
        string? raw = null;
        try
        {
            result = string.IsNullOrWhiteSpace(body)
                ? null
                : body.FromJson<U>(new JsonSerializerOptions() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new CustomDateTimeConverter() } });
        }
        catch (JsonException)
        {
            // A 2xx with unreadable JSON is a real failure; a 4xx/5xx body is just context.
            raw = body.Length > 200 ? body[..200] : body;
        }

        if (result is null)
        {
            result = new U { RawError = raw, ParseFailed = raw is not null && res.IsSuccessStatusCode };
        }
        result.HttpStatusCode = res.StatusCode;
        return result;
    }

    public async Task<U> Call<T, U>(Func<JiraApiRepository, JiraApiBase<T, U>> selector, T request)
        where U : JiraResponseBase, new()
    {
        var s = selector(_repo);
        HttpContent? content = null;
        string url;

        if (s.Method == HttpMethod.Get)
        {
            var props = request!.GetType().GetProperties();
            var expands = props.Select(a => a.GetCustomAttribute<ExpandAttribute>()).OfType<ExpandAttribute>().Select(a => $"expand={a.Value}").ToList();
            url = $"{BaseUrl}/rest/api/2/{s.Address}?{expands.StringJoin("&")}";
        }
        else
        {
            var json = request!.ToJson(new JsonSerializerOptions() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            content = new StringContent(json, Encoding.UTF8, MediaTypeNames.Application.Json);
            url = $"{BaseUrl}/rest/api/2/{s.Address}";
        }

        var res = await SendAsync(s.Method, url, content);
        return await ReadAsync<U>(res);
    }
}
