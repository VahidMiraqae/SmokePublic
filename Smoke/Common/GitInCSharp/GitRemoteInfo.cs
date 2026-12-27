namespace Smoke.Common.GitInCSharp;

public enum GitHostProvider
{
    Unknown,
    GitHub,
    GitLab,
    Bitbucket,
    AzureDevOps,
}

/// <summary>
/// What's needed to build a "create merge/pull request" URL for a remote, resolved once from
/// its `git remote get-url` output. Detection is by hostname, so a self-hosted instance whose
/// domain happens not to contain its product name (an internal GitLab at "git.example.com",
/// say) will come back <see cref="GitHostProvider.Unknown"/> rather than guessed wrong.
/// </summary>
public class GitRemoteInfo
{
    public required GitHostProvider Provider { get; init; }

    /// <summary>https://host/path to the project, no trailing slash, no ".git".</summary>
    public required string WebBaseUrl { get; init; }

    // Azure DevOps needs org/project/repo as separate segments rather than one opaque path.
    public string? Organization { get; init; }
    public string? Project { get; init; }
    public string? Repository { get; init; }

    /// <summary>
    /// The URL for the host's "create merge/pull request" page, pre-filled with the source and
    /// target branch, or null if the provider isn't one this can build a link for.
    /// </summary>
    public string? BuildCreateMergeRequestUrl(string sourceBranch, string targetBranch)
    {
        string Enc(string s) => Uri.EscapeDataString(s);

        return Provider switch
        {
            // https://docs.gitlab.com/ee/user/project/merge_requests/creating_merge_requests.html#new-merge-request-from-a-url-with-a-query-string
            GitHostProvider.GitLab =>
                $"{WebBaseUrl}/-/merge_requests/new?merge_request%5Bsource_branch%5D={Enc(sourceBranch)}&merge_request%5Btarget_branch%5D={Enc(targetBranch)}",

            // https://docs.github.com/en/pull-requests/collaborating-with-pull-requests/proposing-changes-to-your-work-with-pull-requests/creating-a-pull-request#creating-the-pull-request
            GitHostProvider.GitHub =>
                $"{WebBaseUrl}/compare/{Enc(targetBranch)}...{Enc(sourceBranch)}?expand=1",

            // Bitbucket Cloud's compose-pull-request query params. Untested against a live
            // instance -- none of the repos this app manages are on Bitbucket.
            GitHostProvider.Bitbucket =>
                $"{WebBaseUrl}/pull-requests/new?source={Enc(sourceBranch)}&dest={Enc(targetBranch)}",

            // https://learn.microsoft.com/en-us/azure/devops/repos/git/pull-requests-url
            // Untested against a live instance -- none of the repos this app manages are on Azure DevOps.
            GitHostProvider.AzureDevOps =>
                $"{WebBaseUrl}/pullrequestcreate?sourceRef={Enc(sourceBranch)}&targetRef={Enc(targetBranch)}",

            _ => null,
        };
    }
}

/// <summary>Turns a `git remote get-url` value into a <see cref="GitRemoteInfo"/>.</summary>
public static class GitRemoteParser
{
    public static GitRemoteInfo? Parse(string? remoteUrl)
    {
        if (string.IsNullOrWhiteSpace(remoteUrl)) return null;
        remoteUrl = remoteUrl.Trim();

        string host;
        string path;

        if (remoteUrl.Contains("://"))
        {
            if (!Uri.TryCreate(remoteUrl, UriKind.Absolute, out var uri)) return null;
            host = uri.Host;
            path = uri.AbsolutePath.Trim('/');
        }
        else
        {
            // scp-like syntax: [user@]host:path (e.g. "git@github.com:org/repo.git").
            // The colon here is a separator, not a port -- ssh URLs that need a port use the
            // ssh:// form above instead.
            var afterAt = remoteUrl[(remoteUrl.IndexOf('@') + 1)..];
            var colon = afterAt.IndexOf(':');
            if (colon <= 0) return null;

            host = afterAt[..colon];
            path = afterAt[(colon + 1)..].TrimStart('/');

            // A Windows local path like "C:\repo" parses as host="C", which isn't a real host.
            if (host.Length <= 2 || host.Contains('\\')) return null;
        }

        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^4];
        }

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(path)) return null;

        var hostLower = host.ToLowerInvariant();

        if (hostLower.Contains("github"))
        {
            return new GitRemoteInfo { Provider = GitHostProvider.GitHub, WebBaseUrl = $"https://{host}/{path}" };
        }

        if (hostLower.Contains("gitlab"))
        {
            return new GitRemoteInfo { Provider = GitHostProvider.GitLab, WebBaseUrl = $"https://{host}/{path}" };
        }

        if (hostLower.Contains("bitbucket"))
        {
            return new GitRemoteInfo { Provider = GitHostProvider.Bitbucket, WebBaseUrl = $"https://{host}/{path}" };
        }

        var azureDevOps = ParseAzureDevOps(hostLower, host, path);
        if (azureDevOps is not null) return azureDevOps;

        return new GitRemoteInfo { Provider = GitHostProvider.Unknown, WebBaseUrl = $"https://{host}/{path}" };
    }

    private static GitRemoteInfo? ParseAzureDevOps(string hostLower, string host, string path)
    {
        var isModernHost = hostLower is "dev.azure.com" or "ssh.dev.azure.com";
        var isLegacyHost = hostLower.EndsWith(".visualstudio.com");
        if (!isModernHost && !isLegacyHost) return null;

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? org = null, project = null, repo = null;

        if (hostLower == "ssh.dev.azure.com")
        {
            // git@ssh.dev.azure.com:v3/{org}/{project}/{repo} -- no "_git" segment over ssh.
            if (segments.Length >= 4 && segments[0] == "v3")
            {
                org = segments[1];
                project = segments[2];
                repo = segments[3];
            }
        }
        else if (isLegacyHost)
        {
            // https://{org}.visualstudio.com/{project}/_git/{repo}
            org = hostLower.Split('.')[0];
            var gitIndex = Array.IndexOf(segments, "_git");
            if (gitIndex > 0 && gitIndex + 1 < segments.Length)
            {
                project = string.Join("/", segments[..gitIndex]);
                repo = segments[gitIndex + 1];
            }
        }
        else
        {
            // https://dev.azure.com/{org}/{project}/_git/{repo}
            var gitIndex = Array.IndexOf(segments, "_git");
            if (gitIndex >= 1 && gitIndex + 1 < segments.Length)
            {
                org = segments[0];
                project = string.Join("/", segments[1..gitIndex]);
                repo = segments[gitIndex + 1];
            }
        }

        if (org is null || project is null || repo is null) return null;

        // On a legacy *.visualstudio.com host, the org is already the subdomain, so it must not
        // also appear in the path or the URL doubles up as ".../org/org/project/_git/repo".
        var webBaseUrl = isLegacyHost
            ? $"https://{host}/{project}/_git/{repo}"
            : $"https://dev.azure.com/{org}/{project}/_git/{repo}";

        return new GitRemoteInfo
        {
            Provider = GitHostProvider.AzureDevOps,
            WebBaseUrl = webBaseUrl,
            Organization = org,
            Project = project,
            Repository = repo,
        };
    }
}
