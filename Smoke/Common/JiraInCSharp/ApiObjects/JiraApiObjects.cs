using System.Text.Json;
using System.Text.Json.Serialization;

namespace Smoke.Common.JiraInCSharp.ApiObjects;




public class Groups
{
    public int Size { get; set; }
    public NameSelf[]? Items { get; set; }
}

public class NameSelf
{
    public string? Name { get; set; }
    public string? Self { get; set; }
}

public class ApplicationRoles
{
    public int Size { get; set; }
    public KeyNameString[]? Items { get; set; }
}

public class KeyNameString
{
    public string? Key { get; set; }
    public string? Name { get; set; }
}

public class JiraIssue
{
    public string? Expand { get; set; }
    public string Id { get; set; } = null!;
    public string Self { get; set; } = null!;
    public string Key { get; set; } = null!;
    public JiraIssueFields Fields { get; set; } = new();
}

public class JiraIssueFields
{
    public Issuetype? Issuetype { get; set; }
    public int? Timespent { get; set; }
    public Project? Project { get; set; }
    public JiraVersion[]? FixVersions { get; set; }
    public int? Aggregatetimespent { get; set; }
    public ResolutionField? Resolution { get; set; }
    public DateTime? Resolutiondate { get; set; }
    public int Workratio { get; set; }
    public DateTime? LastViewed { get; set; }
    public Watches? Watches { get; set; }
    public DateTime? Created { get; set; }
    public PriorityField? Priority { get; set; }
    public string[]? Labels { get; set; }
    public int? Timeestimate { get; set; }
    public int? Aggregatetimeoriginalestimate { get; set; }
    public JiraVersion[]? Versions { get; set; }
    public Issuelink[]? Issuelinks { get; set; }
    public JiraUser? Assignee { get; set; }
    public DateTime? Updated { get; set; }
    public IssueStatus? Status { get; set; }
    public JiraComponent[]? Components { get; set; }
    public int? Timeoriginalestimate { get; set; }
    public string? Description { get; set; }
    public Timetracking? Timetracking { get; set; }
    public JiraAttachment[]? Attachment { get; set; }
    public int? Aggregatetimeestimate { get; set; }
    public string? Summary { get; set; }
    public JiraUser? Creator { get; set; }
    public object[]? Subtasks { get; set; }
    public JiraUser? Reporter { get; set; }
    public IssueProgress? Aggregateprogress { get; set; }
    public object? Environment { get; set; }
    public DateTime? Duedate { get; set; }
    public IssueProgress? Progress { get; set; }
    public CommentField? Comment { get; set; }
    public VotesClass? Votes { get; set; }
    public WorklogField? Worklog { get; set; }


    public JiraUser? Customfield_11201 { get; set; }
    public ValueField[]? Customfield_12403 { get; set; }
    public ValueField? Customfield_12200 { get; set; }
    public ValueField? Customfield_12202 { get; set; }
    public ValueField[]? Customfield_12400 { get; set; }
    public JiraUser? Customfield_10804 { get; set; }
    public ValueField? Customfield_11603 { get; set; }


    public string? Customfield_10105 { get; set; }
    public string? Customfield_10101 { get; set; }
    public string? Customfield_10000 { get; set; }
    public string[]? Customfield_12000 { get; set; }
    public string[]? Customfield_10100 { get; set; }

    public object? Customfield_10500 { get; set; }
    public object? Customfield_10501 { get; set; }
    public object? Customfield_10502 { get; set; }
    public object? Customfield_10107 { get; set; }
    public object? Customfield_10900 { get; set; }
    public object? Customfield_10901 { get; set; }
    public object? Customfield_10902 { get; set; }
    public object? Customfield_10903 { get; set; }
    public object? Customfield_10904 { get; set; }
    public object? Customfield_12001 { get; set; }
    public object? Customfield_11900 { get; set; }
    public object? Customfield_11901 { get; set; }
    public object? Customfield_11904 { get; set; }
    public object? Customfield_11903 { get; set; }
    public object? Customfield_11906 { get; set; }
    public object? Customfield_11905 { get; set; }
    public object? Customfield_12100 { get; set; }
    public object? Customfield_12301 { get; set; }
    public object? Customfield_12300 { get; set; }
    public object? Customfield_12302 { get; set; }
    public object? Customfield_11601 { get; set; }
    public object? Customfield_11600 { get; set; }
    public object? Customfield_11602 { get; set; }
    public object[]? Customfield_11902 { get; set; }

    /// <summary>Every field the POCO does not name explicitly, including all
    /// customfield_* entries. Lets callers read instance-specific fields such as
    /// a "Reviewer" picker without a code change per field.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement> ExtraFields { get; set; } = new();

}

public class Project
{
    public string? Self { get; set; }
    public string? Id { get; set; }
    public string? Key { get; set; }
    public string? Name { get; set; }
    public string? ProjectTypeKey { get; set; }
    public Dictionary<string, string>? AvatarUrls { get; set; }
}

public class Watches
{
    public string? Self { get; set; }
    public int WatchCount { get; set; }
    public bool IsWatching { get; set; }
}

public class Timetracking
{
    public string? OriginalEstimate { get; set; }
    public string? RemainingEstimate { get; set; }
    public string? TimeSpent { get; set; }
    public int OriginalEstimateSeconds { get; set; }
    public int RemainingEstimateSeconds { get; set; }
    public int TimeSpentSeconds { get; set; }
}

public class IssueProgress
{
    public int Progress { get; set; }
    public int Total { get; set; }
    public int Percent { get; set; }
}

public class CommentField
{
    public JiraComment[]? Comments { get; set; }
    public int MaxResults { get; set; }
    public int Total { get; set; }
    public int StartAt { get; set; }
}

public class JiraComment
{
    public string? Self { get; set; }
    public string? Id { get; set; }
    public JiraUser? Author { get; set; }
    public string? Body { get; set; }
    public JiraUser? UpdateAuthor { get; set; }
    public DateTime Created { get; set; }
    public DateTime Updated { get; set; }
}

public class VotesClass
{
    public string? Self { get; set; }
    public int Votes { get; set; }
    public bool HasVoted { get; set; }
}

public class WorklogField
{
    public int StartAt { get; set; }
    public int MaxResults { get; set; }
    public int Total { get; set; }
    public JiraWorklog[]? Worklogs { get; set; }
}

public class JiraWorklog
{
    public string? Self { get; set; }
    public JiraUser? Author { get; set; }
    public JiraUser? UpdateAuthor { get; set; }
    public string? Comment { get; set; }
    public DateTime Created { get; set; }
    public DateTime Updated { get; set; }
    public DateTime Started { get; set; }
    public string? TimeSpent { get; set; }
    public int TimeSpentSeconds { get; set; }
    public string? Id { get; set; }
    public string? IssueId { get; set; }
}

public class JiraVersion
{
    public string? Self { get; set; }
    public string? Id { get; set; }
    public string? Description { get; set; }
    public string? Name { get; set; }
    public bool Archived { get; set; }
    public bool Released { get; set; }
    public string? ReleaseDate { get; set; }
}

public class Issuelink
{
    public string? Id { get; set; }
    public string? Self { get; set; }
    public IssueType? Type { get; set; }
    public InOrOutwardissue? OutwardIssue { get; set; }
    public InOrOutwardissue? InwardIssue { get; set; }
}

public class IssueType
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Inward { get; set; }
    public string? Outward { get; set; }
    public string? Self { get; set; }
}

public class JiraComponent
{
    public string? Self { get; set; }
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
}

public class JiraAttachment
{
    public string? Self { get; set; }
    public string? Id { get; set; }
    public string? Filename { get; set; }
    public JiraUser? Author { get; set; }
    public DateTime Created { get; set; }
    public int Size { get; set; }
    public string? MimeType { get; set; }
    public string? Content { get; set; }
    public string? Thumbnail { get; set; }
}

public class JiraUser
{
    public string? Self { get; set; }
    public string? Name { get; set; }
    public string? Key { get; set; }
    public Dictionary<string, string>? AvatarUrls { get; set; }
    public string? DisplayName { get; set; }
    public bool Active { get; set; }
    public string? TimeZone { get; set; }
}

public class ValueField
{
    public string? Self { get; set; }
    public string? Value { get; set; }
    public string? Id { get; set; }
    public bool Disabled { get; set; }
}

public class PriorityField
{
    public string? Self { get; set; }
    public string? IconUrl { get; set; }
    public string? Name { get; set; }
    public string? Id { get; set; }
}

public class Issuetype
{
    public string? Self { get; set; }
    public string? Id { get; set; }
    public string? Description { get; set; }
    public string? IconUrl { get; set; }
    public string? Name { get; set; }
    public bool Subtask { get; set; }
    public int AvatarId { get; set; }
}

public class ResolutionField
{
    public string? Self { get; set; }
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
}

public class Statuscategory
{
    public string? Self { get; set; }
    public int Id { get; set; }
    public string? Key { get; set; }
    public string? ColorName { get; set; }
    public string? Name { get; set; }
}

public class IssueStatus
{
    public string? Self { get; set; }
    public string? Description { get; set; }
    public string? IconUrl { get; set; }
    public string? Name { get; set; }
    public string? Id { get; set; }
    public Statuscategory? StatusCategory { get; set; }
}

public class JiraField
{
    public string? Summary { get; set; }
    public IssueStatus? Status { get; set; }
    public PriorityField? Priority { get; set; }
    public Issuetype? Issuetype { get; set; }
}

public class InOrOutwardissue
{
    public string? Id { get; set; }
    public string? Key { get; set; }
    public string? Self { get; set; }
    public JiraField? Fields { get; set; }
}
