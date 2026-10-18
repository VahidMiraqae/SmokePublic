using Svm.Common;
using Svm.Common.JiraInCSharp.ApiObjects;
using Svm.Common.JiraInCSharp.ApiReqRes;
using System.Net.Mime;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Svm.Common.JiraInCSharp;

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
    public bool IsOk => Myself?.IsOk ?? false;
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
        var result = await res.FromJsonToObject<WorklogResponse>(options: new JsonSerializerOptions() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new CustomDateTimeConverter() } });
        result.HttpStatusCode = res.StatusCode;
        return result;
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


    public async Task<U> Call<T, U>(Func<JiraApiRepository, JiraApiBase<T, U>> selector, T request)
        where U : JiranResponseBase
    {
        var s = selector(_repo);
        using var hreqm = new HttpRequestMessage();
        hreqm.Method = s.Method;
        hreqm.Headers.Add("Authorization", $"Basic {_auth}");
        hreqm.Headers.Add("Accept", "application/json");

        var props = request.GetType().GetProperties();

        if (s.Method == HttpMethod.Get)
        {
            var expands = props.Select(a => a.GetCustomAttribute<ExpandAttribute>()).Where(a => a is not null).Select(a => $"expand={a.Value}").ToList();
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
        var result = await res.FromJsonToObject<U>(options: new JsonSerializerOptions() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new CustomDateTimeConverter() } });
        result.HttpStatusCode = res.StatusCode;
        return result;
    }
}
