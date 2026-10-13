using CommunityToolkit.Mvvm.ComponentModel;

namespace GitMyWay.ViewModels;

public partial class GitReflogEntry : AppVm
{
    [ObservableProperty]
    public partial string Id { get; set; }

    /// <summary>e.g. "HEAD@{0}".</summary>
    [ObservableProperty]
    public partial string Ref { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset Date { get; set; }

    /// <summary>The reflog subject -- git's own description of what happened
    /// ("commit: message", "reset: moving to ...", "rebase (finish): ...", etc.).</summary>
    [ObservableProperty]
    public partial string Message { get; set; }

    public string ShortId => Id.Length >= 7 ? Id[..7] : Id;

    // Same delimiter convention as GitCommitLog/GitStash, for the same reason.
    private static readonly char FieldSeparator = (char)0x1F;
    private static readonly char RecordSeparator = (char)0x1E;

    /// <summary>Parses GitRepo.GetReflog's output (hash, reflog selector, date, reflog subject --
    /// joined by FieldSeparator, records joined by RecordSeparator).</summary>
    internal static List<GitReflogEntry> Parse(string result)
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
