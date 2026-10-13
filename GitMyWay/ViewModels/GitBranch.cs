using CommunityToolkit.Mvvm.ComponentModel;
using Svm.Common;
using Svm.Common.GitInCSharp;

namespace GitMyWay.ViewModels;

public partial class GitBranch : AppVm
{
    private List<GitStatusShort> _changes;

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial bool IsCheckedout { get; set; }

    [ObservableProperty]
    public partial bool IsPinned { get; set; }

    [ObservableProperty]
    public partial string? RemoteName { get; set; }

    public bool HasRemote => !string.IsNullOrWhiteSpace(RemoteName);
    public string ChangesCount => Changes.Count > 0 ? Changes.Count.ToString() : "";
    public bool HasChanges => Changes.Count > 0;

    // Hand-written: the getter substitutes an empty list and the setter has a side effect,
    // neither of which [ObservableProperty] can express.
    public List<GitStatusShort> Changes
    {
        get => _changes ?? [];
        set
        {
            if (SetProperty(ref _changes, value))
            {
                Details();
            }
        }
    }

    public string ChangesDescription { get; set; } = "";

    private void Details()
    {
        if (!Changes.Any()) return;
        var s = Changes.GroupBy(a => a.Status).ToDictionary(a => a.Key, a => a.ToList());
        var count1 = s.Values.Sum(a => a.Count);
        var count = s.Values.SelectMany(a => a.Select(b => b.Path)).Distinct().Count();
        ChangesDescription = $"({count}) {s.Select(a => $"{a.Value.Count}{GitStatusShort.MapStatusChar(a.Key)}").StringJoin(" ")}";
    }
}
