using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using Smoke.Data;

namespace Smoke.Services;

/// <summary>One merge request as the GitLab section and the top bar need it.</summary>
public sealed record GitLabMergeRequest(
    int Id,
    int Iid,
    string Title,
    string WebUrl,
    string Project,
    string Author,
    string TargetBranch,
    bool Draft,
    DateTime UpdatedAt);

/// <summary>Open merge requests: the ones assigned to the token's user, and every open one the token can see. Totals come from GitLab's X-Total header when it sends one.</summary>
public sealed record GitLabMergeRequests(
    IReadOnlyList<GitLabMergeRequest> Assigned,
    int AssignedTotal,
    IReadOnlyList<GitLabMergeRequest> Open,
    int OpenTotal);

/// <summary>
/// Calls the GitLab REST API with the token kept in the Vault entry named "GitLab" (the secret is the
/// personal access token; the URL field is the GitLab address, which is required).
/// Throws InvalidOperationException when the entry is missing or unusable, and HttpRequestException-style errors when GitLab fails.
/// </summary>
public static class GitLabClient
{
    public const string VaultName = "GitLab";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public static async Task<GitLabMergeRequests> FetchAsync()
    {
        var cred = VaultStore.RevealByName(VaultName);
        if (cred is null || string.IsNullOrEmpty(cred.Value.Secret))
            throw new InvalidOperationException("Add a Vault entry named 'GitLab' with a personal access token (read_api scope) as the secret, and the GitLab address in its URL field.");

        var baseUrl = cred.Value.Url?.Trim().TrimEnd('/') ?? string.Empty;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var root) || root.Scheme is not ("https" or "http"))
            throw new InvalidOperationException("The URL in the GitLab Vault entry is missing or not a valid web address.");

        var token = cred.Value.Secret!;
        var assigned = await List(baseUrl, token, "assigned_to_me");
        var open = await List(baseUrl, token, "all");
        return new GitLabMergeRequests(assigned.Items, assigned.Total, open.Items, open.Total);
    }

    private static async Task<(List<GitLabMergeRequest> Items, int Total)> List(string baseUrl, string token, string scope)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{baseUrl}/api/v4/merge_requests?scope={scope}&state=opened&per_page=100&order_by=updated_at&sort=desc");
        request.Headers.Add("PRIVATE-TOKEN", token);
        using var response = await Http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"GitLab answered {(int)response.StatusCode}: {(body.Length > 200 ? body[..200] : body)}");

        using var doc = JsonDocument.Parse(body);
        var items = doc.RootElement.EnumerateArray().Select(Parse).ToList();
        var total = response.Headers.TryGetValues("X-Total", out var values) && int.TryParse(values.FirstOrDefault(), out var n) ? n : items.Count;
        return (items, total);
    }

    private static GitLabMergeRequest Parse(JsonElement e) => new(
        e.GetProperty("id").GetInt32(),
        e.GetProperty("iid").GetInt32(),
        Str(e, "title"),
        Str(e, "web_url"),
        e.TryGetProperty("references", out var refs) ? Str(refs, "full") : string.Empty,
        e.TryGetProperty("author", out var author) ? Str(author, "username") : string.Empty,
        Str(e, "target_branch"),
        e.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True,
        e.TryGetProperty("updated_at", out var updated) && updated.ValueKind == JsonValueKind.String &&
            DateTime.TryParse(updated.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : DateTime.MinValue);

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
}
