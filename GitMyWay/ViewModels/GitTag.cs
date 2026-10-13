using CommunityToolkit.Mvvm.ComponentModel;

namespace GitMyWay.ViewModels;

public partial class GitTag : AppVm
{
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>The commit this tag points to -- for an annotated tag this is the peeled target,
    /// not the tag object's own hash (see GitRepo.GetTags for why).</summary>
    [ObservableProperty]
    public partial string Id { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset Date { get; set; }

    /// <summary>The annotated tag's own message, or the pointed-at commit's subject for a
    /// lightweight tag (git's ref-format falls back to it automatically).</summary>
    [ObservableProperty]
    public partial string Subject { get; set; }

    public string ShortId => Id.Length >= 7 ? Id[..7] : Id;

    // Same delimiter convention as GitCommitLog/GitStash, for the same reason.
    private static readonly char FieldSeparator = (char)0x1F;
    private static readonly char RecordSeparator = (char)0x1E;

    /// <summary>Parses GitRepo.GetTags's output (name, objectname, peeled objectname, creator
    /// date, subject -- joined by FieldSeparator, records joined by RecordSeparator).</summary>
    internal static List<GitTag> Parse(string result)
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
