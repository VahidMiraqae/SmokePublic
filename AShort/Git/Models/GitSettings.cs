using System.Collections.Generic;

namespace AShort.Git.Models;

/// <summary>Persisted git section state for AShort: one entry per open repository tab.</summary>
public class GitSettings
{
    public List<GitRepoConfig> Repos { get; set; } = new();
}

public class GitRepoConfig
{
    /// <summary>Stable id, independent of the directory (which the user can edit).</summary>
    public string Id { get; set; } = string.Empty;

    public string RepositoryDir { get; set; } = string.Empty;

    /// <summary>User-chosen tab name. Null means "use the repository folder's name".</summary>
    public string? DisplayName { get; set; }

    public string? DeveloperName { get; set; }

    public List<string> PinnedBranches { get; set; } = new();

    /// <summary>Remembered so the Create Merge Request prompt is pre-filled next time.</summary>
    public string? LastMergeRequestTargetBranch { get; set; }
}
