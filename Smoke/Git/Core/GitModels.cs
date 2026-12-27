using System;
using System.Collections.Generic;
using System.Linq;
using Smoke.Common.GitInCSharp;

namespace Smoke.Git.Core;

/// <summary>A branch with its current working-tree changes (checked-out branch only).</summary>
public class GitBranch
{
    public string Name { get; set; } = string.Empty;
    public bool IsCheckedout { get; set; }
    public bool IsPinned { get; set; }
    public string? RemoteName { get; set; }
    public bool HasRemote => !string.IsNullOrWhiteSpace(RemoteName);
    public int? AheadCount { get; set; }
    public int? BehindCount { get; set; }
    public List<GitStatusShort> Changes { get; set; } = new();
    public bool HasChanges => Changes.Count > 0;

    /// <summary>"(2) 1M 1?" style summary, matching the desktop app.</summary>
    public string ChangesDescription
    {
        get
        {
            if (Changes.Count == 0) return string.Empty;
            // A file with both staged and unstaged edits yields two entries for one path, so count
            // distinct paths but group per (status, staged) and tag staged parts with '*'.
            var count = Changes.Select(a => a.Path).Distinct().Count();
            var parts = Changes
                .GroupBy(a => new { a.Status, a.IsStaged })
                .OrderBy(a => a.Key.Status)
                .ThenBy(a => a.Key.IsStaged)
                .Select(a => $"{a.Count()}{GitStatusShort.MapStatusChar(a.Key.Status)}{(a.Key.IsStaged ? "*" : "")}");
            return $"({count}) {string.Join(" ", parts)}";
        }
    }
}

public class GitCommitLog
{
    public string Id { get; set; } = string.Empty;
    public bool IsLocal { get; set; }
    public string[] ParentIds { get; set; } = Array.Empty<string>();
    public string AuthorName { get; set; } = string.Empty;
    public string AuthorEmail { get; set; } = string.Empty;
    public DateTimeOffset Date { get; set; }
    public string Message { get; set; } = string.Empty;
    public string ShortId => Id.Length >= 7 ? Id[..7] : Id;

    private static readonly char FieldSeparator = (char)0x1F;
    private static readonly char RecordSeparator = (char)0x1E;

    /// <summary>Parses GitRepo.GetLog output. Control-char delimiters so a message containing
    /// the word "commit" can't corrupt the parse.</summary>
    public static List<GitCommitLog> Parse(string result)
    {
        var list = new List<GitCommitLog>();
        if (string.IsNullOrWhiteSpace(result)) return list;

        var isLocal = true;
        foreach (var record in result.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = record.Trim('\n', '\r').Split(FieldSeparator);
            if (fields.Length < 6) continue;

            if (fields[4].Contains("origin/")) isLocal = false;

            list.Add(new GitCommitLog
            {
                Id = fields[0],
                IsLocal = isLocal,
                AuthorName = fields[1],
                AuthorEmail = fields[2],
                Date = DateTimeOffset.TryParse(fields[3], out var d) ? d : default,
                Message = fields[5],
                ParentIds = fields.Length > 6 ? fields[6].Split(' ', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>(),
            });
        }
        return list;
    }
}

public class GitStash
{
    public string Ref { get; set; } = string.Empty;
    public string Id { get; set; } = string.Empty;
    public DateTimeOffset Date { get; set; }
    public string Message { get; set; } = string.Empty;

    private static readonly char FieldSeparator = (char)0x1F;
    private static readonly char RecordSeparator = (char)0x1E;

    public static List<GitStash> Parse(string result)
    {
        var list = new List<GitStash>();
        if (string.IsNullOrWhiteSpace(result)) return list;

        foreach (var record in result.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = record.Trim('\n', '\r').Split(FieldSeparator);
            if (fields.Length < 4) continue;

            list.Add(new GitStash
            {
                Ref = fields[0],
                Id = fields[1],
                Date = DateTimeOffset.TryParse(fields[2], out var d) ? d : default,
                Message = fields[3],
            });
        }
        return list;
    }
}

public class GitTag
{
    public string Name { get; set; } = string.Empty;
    public string Id { get; set; } = string.Empty;
    public DateTimeOffset Date { get; set; }
    public string Subject { get; set; } = string.Empty;

    private static readonly char FieldSeparator = (char)0x1F;
    private static readonly char RecordSeparator = (char)0x1E;

    public static List<GitTag> Parse(string result)
    {
        var list = new List<GitTag>();
        if (string.IsNullOrWhiteSpace(result)) return list;

        foreach (var record in result.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = record.Trim('\n', '\r').Split(FieldSeparator);
            if (fields.Length < 5) continue;

            var objectName = fields[1];
            var peeledName = fields[2];

            list.Add(new GitTag
            {
                Name = fields[0],
                Id = string.IsNullOrEmpty(peeledName) ? objectName : peeledName,
                Date = DateTimeOffset.TryParse(fields[3], out var d) ? d : default,
                Subject = fields[4],
            });
        }
        return list;
    }
}

public class GitReflogEntry
{
    public string Id { get; set; } = string.Empty;
    public string Ref { get; set; } = string.Empty;
    public DateTimeOffset Date { get; set; }
    public string Message { get; set; } = string.Empty;
    public string ShortId => Id.Length >= 7 ? Id[..7] : Id;

    private static readonly char FieldSeparator = (char)0x1F;
    private static readonly char RecordSeparator = (char)0x1E;

    public static List<GitReflogEntry> Parse(string result)
    {
        var list = new List<GitReflogEntry>();
        if (string.IsNullOrWhiteSpace(result)) return list;

        foreach (var record in result.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = record.Trim('\n', '\r').Split(FieldSeparator);
            if (fields.Length < 4) continue;

            list.Add(new GitReflogEntry
            {
                Id = fields[0],
                Ref = fields[1],
                Date = DateTimeOffset.TryParse(fields[2], out var d) ? d : default,
                Message = fields[3],
            });
        }
        return list;
    }
}

/// <summary>One node in the branch tree sent to the web UI (folders + leaves flattened
/// into a discriminated shape the client renders recursively).</summary>
public class BranchTreeNodeDto
{
    /// <summary>folder | branch | stash | tag | remote</summary>
    public string Kind { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Present for a folder; also the expand/collapse persistence key.</summary>
    public string? FullPath { get; set; }

    public bool IsExpanded { get; set; } = true;

    // Leaf payloads (only the relevant one is set).
    public GitBranch? Branch { get; set; }
    public GitStash? Stash { get; set; }
    public GitTag? Tag { get; set; }
    public string? RemoteBranchName { get; set; }

    public List<BranchTreeNodeDto> Children { get; set; } = new();

    /// <summary>Selection identity across refreshes (branch:/stash:/tag:/remote:).</summary>
    public string? Key { get; set; }
}

/// <summary>One file in the browser diff viewer's left-hand list. Status is the git
/// name-status letter (A/M/D/R/C/T); Additions/Deletions come from --numstat, or 0/0 for a
/// binary file, which the client renders as a notice instead of a patch.</summary>
public class DiffFileDto
{
    public string Path { get; set; } = string.Empty;
    public string? OldPath { get; set; }
    public string Status { get; set; } = string.Empty;
    public int Additions { get; set; }
    public int Deletions { get; set; }
    public bool Binary { get; set; }
}
