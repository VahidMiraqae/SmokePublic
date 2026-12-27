using Smoke.Common;
using System.Text.RegularExpressions;

namespace Smoke.Common.GitInCSharp;

public class GitBranchDoubleVerbose
{
    public string Name { get; set; } = string.Empty;
    public string CommitHash { get; set; } = string.Empty;
    public string CommitMessage { get; set; } = string.Empty;
    public bool IsCurrent { get; set; }
    public string? UpstreamBranch { get; set; }  // e.g., "origin/main"
    public int? AheadCount { get; set; }        // commits ahead of upstream
    public int? BehindCount { get; set; }       // commits behind upstream
    public bool IsTracking { get; set; }        // has upstream tracking

    public override string ToString()
    {
        var details = new List<string>();
        if (IsCurrent) details.Add("*");
        details.Add(Name);
        if (IsTracking)
        {
            details.Add($"[{UpstreamBranch}");
            if (AheadCount.HasValue && AheadCount > 0)
                details.Add($"ahead {AheadCount}");
            if (BehindCount.HasValue && BehindCount > 0)
                details.Add($"behind {BehindCount}");
            if (details.Last().Contains("["))
                details[details.Count - 1] += "]";
            else
                details.Add("]");
        }
        details.Add(CommitHash?.Length > 7 ? CommitHash[..7] : CommitHash ?? "");
        details.Add(CommitMessage ?? "");

        return string.Join(" ", details.Where(x => !string.IsNullOrEmpty(x)));
    }

    /// <summary>
    /// Parses the output of `git branch -vv` command
    /// </summary>
    /// <param name="gitBranchOutput">Raw output from git branch -vv</param>
    /// <returns>List of GitBranchInfo objects</returns>
    public static List<GitBranchDoubleVerbose> ParseGitBranch(string gitBranchOutput)
    {
        var branches = new List<GitBranchDoubleVerbose>();

        if (string.IsNullOrWhiteSpace(gitBranchOutput))
            return branches;

        var lines = gitBranchOutput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        // Regex patterns
        var trackingPattern = new Regex(@"\[(?:([^:]+):?\s*(?:ahead\s+(\d+))?\s*(?:,?\s*behind\s+(\d+)))?\]");
        var commitPattern = new Regex(@"([a-f0-9]+)\s+(.+)$");

        foreach (var line in lines)
        {
            var branchInfo = new GitBranchDoubleVerbose();

            // Check if this is the current branch (starts with "* ")
            if (line.StartsWith("* "))
            {
                branchInfo.IsCurrent = true;
                branchInfo.Name = line[2..].Split(' ')[0];
            }
            else if (line.StartsWith("  "))
            {
                branchInfo.IsCurrent = false;
                branchInfo.Name = line[2..].Split(' ')[0];
            }
            else
            {
                continue; // Invalid format
            }

            // Get the rest of the line after branch name
            string remainingLine = line[((branchInfo.IsCurrent ? 2 : 2) + branchInfo.Name.Length)..].TrimStart();

            // Extract tracking information
            var trackingMatch = trackingPattern.Match(remainingLine);
            if (trackingMatch.Success)
            {
                branchInfo.IsTracking = true;
                branchInfo.UpstreamBranch = trackingMatch.Groups[1].Value;

                if (trackingMatch.Groups[2].Success)
                    branchInfo.AheadCount = int.Parse(trackingMatch.Groups[2].Value);

                if (trackingMatch.Groups[3].Success)
                    branchInfo.BehindCount = int.Parse(trackingMatch.Groups[3].Value);

                // Remove the tracking info from remaining line
                remainingLine = trackingPattern.Replace(remainingLine, "").Trim();
            }

            // Extract commit hash and message
            var commitMatch = commitPattern.Match(remainingLine);
            if (commitMatch.Success)
            {
                branchInfo.CommitHash = commitMatch.Groups[1].Value;
                branchInfo.CommitMessage = commitMatch.Groups[2].Value;
            }

            branches.Add(branchInfo);
        }

        return branches;
    }

    /// <summary>
    /// Alternative simpler parser for git branch -vv output
    /// </summary>
    public static List<GitBranchDoubleVerbose> ParseSimple(string gitBranchOutput)
    {
        var branches = new List<GitBranchDoubleVerbose>();

        if (string.IsNullOrWhiteSpace(gitBranchOutput))
            return branches;

        foreach (var line in gitBranchOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmedLine = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmedLine))
                continue;

            var branch = new GitBranchDoubleVerbose
            {
                IsCurrent = line.TrimStart().StartsWith("*"),
                Name = ExtractBranchName(trimmedLine)
            };

            // Extract commit hash (first 40-char hex or shorter)
            var hashMatch = Regex.Match(trimmedLine, @"\b([a-f0-9]{7,40})\b");
            if (hashMatch.Success)
                branch.CommitHash = hashMatch.Groups[1].Value;

            // Extract tracking info
            var trackingMatch = Regex.Match(trimmedLine, @"\[([^\]]+)\]");
            if (trackingMatch.Success)
            {
                branch.IsTracking = true;
                var trackingText = trackingMatch.Groups[1].Value;

                var parts = trackingText.SplitClean(':');
                if (parts.Length > 1 && parts[1] == "gone")
                {
                    branch.UpstreamBranch = null;
                }
                else
                {
                    branch.UpstreamBranch = parts[0];
                }

                if (parts.Length > 1)
                {
                    var aheadMatch = Regex.Match(parts[1], @"ahead\s+(\d+)");
                    if (aheadMatch.Success)
                        branch.AheadCount = int.Parse(aheadMatch.Groups[1].Value);

                    var behindMatch = Regex.Match(parts[1], @"behind\s+(\d+)");
                    if (behindMatch.Success)
                        branch.BehindCount = int.Parse(behindMatch.Groups[1].Value);
                }
            }

            // Extract commit message (everything after commit hash)
            if (!string.IsNullOrEmpty(branch.CommitHash))
            {
                var hashIndex = trimmedLine.IndexOf(branch.CommitHash);
                if (hashIndex >= 0)
                {
                    var afterHash = trimmedLine[(hashIndex + branch.CommitHash.Length)..].Trim();
                    if (!string.IsNullOrEmpty(afterHash))
                        branch.CommitMessage = afterHash;
                }
            }

            branches.Add(branch);
        }

        return branches;
    }

    private static string ExtractBranchName(string line)
    {
        // git branch -vv's marker column is exactly one character -- '*' for the current branch,
        // '+' for a branch checked out in another linked worktree, or a space for neither --
        // always followed by exactly one more space before the branch name. TrimStart('*', ' ')
        // used to also silently strip a leading '+' (it isn't in that char set, so it was left
        // in place, but paired with the following space it was mistaken for the whole name):
        // "+ feature/foo ..." parsed as Name="+" instead of "feature/foo". Checking line[1] is a
        // space (never true inside a real branch name -- git rejects spaces in ref names) makes
        // this exact, not just a broader trim, so a branch legitimately named "+foo" is untouched.
        var withoutMarker = line.Length >= 2 && line[0] is '*' or '+' or ' ' && line[1] == ' '
            ? line[2..]
            : line.TrimStart(' ');

        // Branch name is the first word
        var spaceIndex = withoutMarker.IndexOf(' ');
        if (spaceIndex > 0)
            return withoutMarker[..spaceIndex];

        return withoutMarker;
    }
}