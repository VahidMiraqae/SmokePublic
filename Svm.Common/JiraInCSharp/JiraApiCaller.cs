using Svm.Common;
using Svm.Common.JiraInCSharp.ApiObjects;
using Svm.Common.JiraInCSharp.ApiReqRes;
using System.Net.Mime;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Svm.Common.JiraInCSharp;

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
    private string _auth;
    public string BaseUrl { get; }

    /// <summary>Every status defined on the instance, with its name and category.
    /// Used once per host to seed the colour palette.</summary>
    public async Task<List<JiraStatusInfo>> GetStatusesAsync()
    {
        var result = new List<JiraStatusInfo>();
        using var hreqm = new HttpRequestMessage();
        hreqm.Method = HttpMethod.Get;
        hreqm.Headers.Add("Authorization", $"Basic {_auth}");
        hreqm.Headers.Add("Accept", "application/json");
        hreqm.RequestUri = new Uri($"{BaseUrl}/rest/api/2/status");

        using var hc = new HttpClient();
        var res = await hc.SendAsync(hreqm);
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
        using var hreqm = new HttpRequestMessage();
        hreqm.Method = HttpMethod.Get;
        hreqm.Headers.Add("Authorization", $"Basic {_auth}");
        hreqm.Headers.Add("Accept", "application/json");
        hreqm.RequestUri = new Uri($"{BaseUrl}/rest/api/2/priority");

        using var hc = new HttpClient();
        var res = await hc.SendAsync(hreqm);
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
        using var hreqm = new HttpRequestMessage();
        hreqm.Method = HttpMethod.Get;
        hreqm.Headers.Add("Authorization", $"Basic {_auth}");
        hreqm.Headers.Add("Accept", "application/json");
        hreqm.RequestUri = new Uri($"{BaseUrl}/rest/api/2/field");

        using var hc = new HttpClient();
        var res = await hc.SendAsync(hreqm);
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

    /// <summary>Fetches an instance URL with the stored credentials and returns the raw
    /// bytes plus content type. Used to proxy avatars, which a browser cannot
    /// authenticate for on a private instance.</summary>
    public async Task<(byte[] Bytes, string ContentType)> GetBinaryAsync(string url)
    {
        using var hreqm = new HttpRequestMessage();
        hreqm.Method = HttpMethod.Get;
        hreqm.Headers.Add("Authorization", $"Basic {_auth}");
        hreqm.RequestUri = new Uri(url);

        using var hc = new HttpClient();
        var res = await hc.SendAsync(hreqm);
        if (!res.IsSuccessStatusCode) return (Array.Empty<byte>(), string.Empty);

        var bytes = await res.Content.ReadAsByteArrayAsync();
        var contentType = res.Content.Headers.ContentType?.MediaType ?? "image/png";
        return (bytes, contentType);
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
            // (+0330, not +03:30). The zzz specifier emits the colon form,
            // which Jira rejects with a 500. The doc comment above already
            // documents the +0000 shape.
            Started = started.ToString("yyyy-MM-ddTHH:mm:ss.fff") + started.ToString("zzz").Replace(":", "")
        };

        var json = body.ToJson(new JsonSerializerOptions() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        using var hreqm = new HttpRequestMessage();
        hreqm.Method = HttpMethod.Post;
        hreqm.Headers.Add("Authorization", $"Basic {_auth}");
        hreqm.Headers.Add("Accept", "application/json");
        hreqm.Content = new StringContent(json, Encoding.UTF8, MediaTypeNames.Application.Json);
        hreqm.RequestUri = new Uri($"{BaseUrl}/rest/api/2/issue/{issueKey}/worklog");

        using var hc = new HttpClient();
        var res = await hc.SendAsync(hreqm);
        return await ReadAsync<WorklogResponse>(res);
    }


    /// <summary>
    /// Worklogs for an issue that started at or after <paramref name="since"/>.
    /// The worklog collection embedded in an issue (and in search results) is
    /// only the FIRST page, oldest first, ~20 entries. Today's entries on a busy
    /// issue therefore live on a later page and are invisible there. The
    /// dedicated endpoint supports a "startedAfter" filter, so this returns
    /// exactly the recent entries however many pages the issue has.
    /// </summary>
    public async Task<List<JiraWorklog>> GetWorklogsStartedAfterAsync(string issueKey, DateTime since)
    {
        const int pageSize = 500;
        const int maxPages = 40;

        var all = new List<JiraWorklog>();
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new CustomDateTimeConverter() }
        };

        var startAt = 0;
        for (var page = 0; page < maxPages; page++)
        {
            using var hreqm = new HttpRequestMessage();
            hreqm.Method = HttpMethod.Get;
            hreqm.Headers.Add("Authorization", $"Basic {_auth}");
            hreqm.Headers.Add("Accept", "application/json");
            hreqm.RequestUri = new Uri(
                $"{BaseUrl}/rest/api/2/issue/{Uri.EscapeDataString(issueKey)}/worklog" +
                $"?startAt={startAt}&maxResults={pageSize}");

            using var hc = new HttpClient();
            var res = await hc.SendAsync(hreqm);
            if (!res.IsSuccessStatusCode) break;

            var pageData = await res.FromJsonToObject<WorklogField>(options: options);
            var items = pageData?.Worklogs;
            if (items is null || items.Length == 0) break;

            foreach (var w in items) all.Add(w);
            startAt += items.Length;
            if (pageData!.Total <= startAt) break;
        }

        // Filter locally: the server-side startedAfter parameter is not
        // honoured by every Jira version (ours ignored it and returned all).
        return all.Where(w => w.Started >= since).ToList();
    }


    /// <summary>Turns a response into <typeparamref name="U"/> without throwing on a
    /// non-JSON or empty body (error pages), and records a lost session.</summary>
    private async Task<U> ReadAsync<U>(HttpResponseMessage res) where U : JiranResponseBase, new()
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
        where U : JiranResponseBase, new()
    {
        var s = selector(_repo);
        using var hreqm = new HttpRequestMessage();
        hreqm.Method = s.Method;
        hreqm.Headers.Add("Authorization", $"Basic {_auth}");
        hreqm.Headers.Add("Accept", "application/json");

        var props = request!.GetType().GetProperties();

        if (s.Method == HttpMethod.Get)
        {
            var expands = props.Select(a => a.GetCustomAttribute<ExpandAttribute>()).OfType<ExpandAttribute>().Select(a => $"expand={a.Value}").ToList();
            hreqm.RequestUri = new Uri($"{BaseUrl}/rest/api/2/{s.Address}?{expands.StringJoin("&")}");
        }
        else
        {
            var json = request.ToJson(new JsonSerializerOptions() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            hreqm.Content = new StringContent(json, Encoding.UTF8, MediaTypeNames.Application.Json);
            hreqm.RequestUri = new Uri($"{BaseUrl}/rest/api/2/{s.Address}");
        }

        using var hc = new HttpClient();
        var res = await hc.SendAsync(hreqm);
        return await ReadAsync<U>(res);
    }
}
