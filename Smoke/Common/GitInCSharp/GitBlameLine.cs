namespace Smoke.Common.GitInCSharp;

/// <summary>One line of a file with the commit that last changed it.</summary>
public class GitBlameLine
{
    public int LineNumber { get; set; }
    public string CommitId { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public DateTimeOffset Date { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string ShortId => CommitId.Length >= 7 ? CommitId[..7] : CommitId;

    /// <summary>Parses `git blame --porcelain`. A commit's author, time and summary are printed only
    /// the first time it appears, so they are remembered per commit id for its later lines.</summary>
    public static List<GitBlameLine> Parse(string porcelain)
    {
        var lines = new List<GitBlameLine>();
        if (string.IsNullOrEmpty(porcelain)) return lines;

        var commits = new Dictionary<string, GitBlameLine>();
        GitBlameLine? current = null;
        foreach (var raw in porcelain.Split('\n'))
        {
            var text = raw.TrimEnd('\r');
            if (text.StartsWith('\t'))
            {
                if (current is not null) current.Content = text[1..];
                lines.Add(current!);
                current = null;
                continue;
            }

            var parts = text.Split(' ');
            if (current is null)
            {
                if (parts.Length < 3 || parts[0].Length != 40 || !int.TryParse(parts[2], out var lineNumber)) continue;
                current = new GitBlameLine { CommitId = parts[0], LineNumber = lineNumber };
                if (commits.TryGetValue(parts[0], out var known))
                {
                    current.Author = known.Author;
                    current.Date = known.Date;
                    current.Summary = known.Summary;
                }
                else commits[parts[0]] = current;
            }
            else if (text.StartsWith("author ", StringComparison.Ordinal)) current.Author = text["author ".Length..];
            else if (text.StartsWith("author-time ", StringComparison.Ordinal) && long.TryParse(parts[1], out var seconds))
                current.Date = DateTimeOffset.FromUnixTimeSeconds(seconds);
            else if (text.StartsWith("summary ", StringComparison.Ordinal)) current.Summary = text["summary ".Length..];
        }
        return lines;
    }
}
