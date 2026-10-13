using CommunityToolkit.Mvvm.ComponentModel;

namespace GitMyWay.ViewModels;

public partial class GitCommitLog : AppVm
{
    [ObservableProperty]
    public partial string Id { get; set; }

    [ObservableProperty]
    public partial bool IsLocal { get; set; }

    [ObservableProperty]
    public partial string AuthorName { get; set; }

    [ObservableProperty]
    public partial string AuthorEmail { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset Date { get; set; }

    [ObservableProperty]
    public partial string Message { get; set; }

    public string ShortId => Id.Length >= 7 ? Id[..7] : Id;

    // Unit/record separator control characters (ASCII 0x1F / 0x1E) -- written as (char) casts
    // rather than literals so the delimiters are unambiguous in source, not just in the file.
    private static readonly char FieldSeparator = (char)0x1F;
    private static readonly char RecordSeparator = (char)0x1E;

    /// <summary>
    /// Parses GitRepo.GetLog's per-commit output (hash, author name, author email, author date,
    /// ref names/decoration, subject -- joined by FieldSeparator, records joined by
    /// RecordSeparator). Using control characters as delimiters, rather than the plain-text
    /// "commit"-based splitting this used to do, means a commit message containing the word
    /// "commit" (an extremely common word to write) can no longer corrupt the parse.
    /// </summary>
    internal static List<GitCommitLog> Parse(string result)
    {
        var list = new List<GitCommitLog>();
        if (string.IsNullOrWhiteSpace(result)) return list;

        // git lists newest-first, so the first record decorated with an origin ref (and every
        // record after it, all older) is necessarily already pushed -- this flag never flips back.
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
                Date = DateTimeOffset.Parse(fields[3]),
                Message = fields[5],
            });
        }
        return list;
    }
}
