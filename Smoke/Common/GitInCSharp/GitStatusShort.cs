namespace Smoke.Common.GitInCSharp;

public class GitStatusShort
{
    public string Path { get; set; } = string.Empty;
    public GitChangeType Status { get; set; }
    public string? OriginalPath { get; set; } // For renamed/copied files
    public bool IsStaged { get; set; }
    public bool IsUnstaged { get; set; }

    public override string ToString()
    {
        if (!string.IsNullOrEmpty(OriginalPath))
            return $"{Status}: {Path} (was: {OriginalPath})";
        return $"{Status}: {Path}";
    }

    public static List<GitStatusShort> Make(string gitStatusOutput)
    {
        var entries = new List<GitStatusShort>();

        if (string.IsNullOrWhiteSpace(gitStatusOutput))
            return entries;

        var lines = gitStatusOutput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var line in lines)
        {
            if (line.Length < 3) continue; // Minimum format: "XY path"

            char stagedStatus = line[0];
            char unstagedStatus = line[1];
            string path = line[3..].Trim();

            // Git wraps a path containing spaces in double quotes; strip them so the
            // path matches what is on disk and works with git's own path arguments.
            static string Unquote(string s)
            {
                s = s.Trim();
                return s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;
            }

            // Handle renamed/copied files which have " -> " in the path
            string? originalPath = null;
            if (path.Contains(" -> "))
            {
                var parts = path.Split(new[] { " -> " }, StringSplitOptions.None);
                originalPath = Unquote(parts[0]);
                path = Unquote(parts[1]);
            }
            else
            {
                path = Unquote(path);
            }

            // Process staged changes (first character)
            if (stagedStatus != ' ' && stagedStatus != '?')
            {
                var entry = new GitStatusShort
                {
                    Path = path,
                    OriginalPath = originalPath,
                    Status = MapStatusChar(stagedStatus, true),
                    IsStaged = true,
                    IsUnstaged = false
                };
                entries.Add(entry);
            }

            // Process unstaged changes (second character)
            if (unstagedStatus != ' ')
            {
                var entry = new GitStatusShort
                {
                    Path = path,
                    OriginalPath = originalPath,
                    Status = MapStatusChar(unstagedStatus, false),
                    IsStaged = false,
                    IsUnstaged = true
                };
                entries.Add(entry);
            }
        }

        return entries;

        static GitChangeType MapStatusChar(char statusChar, bool isStaged)
        {
            // Handle the two-character status codes first
            switch (statusChar)
            {
                case 'M': return isStaged ? GitChangeType.ModifiedStaged : GitChangeType.Modified;
                case 'A': return isStaged ? GitChangeType.AddedStaged : GitChangeType.Added;
                case 'D': return isStaged ? GitChangeType.DeletedStaged : GitChangeType.Deleted;
                case 'R': return isStaged ? GitChangeType.RenamedStaged : GitChangeType.Renamed;
                case 'C': return isStaged ? GitChangeType.CopiedStaged : GitChangeType.Copied;
                case 'T': return isStaged ? GitChangeType.TypeChangedStaged : GitChangeType.TypeChanged;
                case 'U': return GitChangeType.Unmerged;
                case '?': return GitChangeType.Untracked;
                case '!': return GitChangeType.Ignored;
                default: return GitChangeType.Unmodified;
            }
        }


    }

    public static char MapStatusChar(GitChangeType changeType)
    {
        return changeType switch
        {
            GitChangeType.Modified => 'M',
            GitChangeType.Added => 'A',
            GitChangeType.Deleted => 'D',
            GitChangeType.Renamed => 'R',
            GitChangeType.Copied => 'C',
            GitChangeType.TypeChanged => 'T',
            GitChangeType.Unmerged => 'U',
            GitChangeType.Untracked => '?',
            GitChangeType.Ignored => '!',

            GitChangeType.ModifiedStaged => 'M',
            GitChangeType.AddedStaged => 'A',
            GitChangeType.DeletedStaged => 'D',
            GitChangeType.RenamedStaged => 'R',
            GitChangeType.CopiedStaged => 'C',
            GitChangeType.TypeChangedStaged => 'T',

            GitChangeType.Unmodified => ' ',
            _ => ' ' // Default for unknown status
        };
    }
}
