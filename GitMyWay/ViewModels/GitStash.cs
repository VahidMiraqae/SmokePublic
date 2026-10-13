using CommunityToolkit.Mvvm.ComponentModel;

namespace GitMyWay.ViewModels;

public partial class GitStash : AppVm
{
    /// <summary>e.g. "stash@{0}" -- what every stash command below takes as its argument.</summary>
    [ObservableProperty]
    public partial string Ref { get; set; }

    [ObservableProperty]
    public partial string Id { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset Date { get; set; }

    /// <summary>The reflog subject -- git's own auto-generated "On branch: ..." text, or the
    /// custom message passed to GitRepo.StashSave.</summary>
    [ObservableProperty]
    public partial string Message { get; set; }

    public string ShortId => Id.Length >= 7 ? Id[..7] : Id;

    // Same delimiter convention as GitCommitLog.Parse, for the same reason -- a stash message is
    // user-authored text and must not be able to corrupt the parse.
    private static readonly char FieldSeparator = (char)0x1F;
    private static readonly char RecordSeparator = (char)0x1E;

    /// <summary>Parses GitRepo.GetStashList's output (ref, commit hash, author date, reflog
    /// subject -- joined by FieldSeparator, records joined by RecordSeparator).</summary>
    internal static List<GitStash> Parse(string result)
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
                Date = DateTimeOffset.Parse(fields[2]),
                Message = fields[3],
            });
        }
        return list;
    }
}
