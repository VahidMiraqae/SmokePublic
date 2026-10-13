using CommunityToolkit.Mvvm.ComponentModel;
using Svm.Common.JiraInCSharp;
using System.Collections.ObjectModel;

namespace GitMyWay.ViewModels;

public partial class TaskMainVm : TaskBaseVm
{
    public JiraApiCaller JiraApiCaller { get; set; }

    [ObservableProperty]
    public partial string JiraUser { get; set; }

    [ObservableProperty]
    public partial DisplayTaskVm SelectedTask { get; set; }

    [ObservableProperty]
    public partial string JqlSearch { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DisplayTaskVm> DisplayTasks { get; set; }

    /// <summary>Named JQL queries the user has saved, global across every repo.</summary>
    [ObservableProperty]
    public partial ObservableCollection<SavedQuery> SavedQueries { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteSavedQueryCommand))]
    public partial SavedQuery? SelectedSavedQuery { get; set; }

    public TaskMainVm(JiraApiCaller jac, MainVm mainVm) : base(mainVm)
    {
        // Partial properties cannot carry initializers, so the former field initializers live here.
        JqlSearch = "Assignee = currentUser() AND status not in (Done, Closed, Cancelled)";
        DisplayTasks = [];
        SavedQueries = new ObservableCollection<SavedQuery>(mainVm.Configs.SavedQueries ?? []);

        JiraApiCaller = jac;
        JiraUser = jac.Myself?.DisplayName;

        ColumnVisibility = new ColumnVisibilityViewModel(mainVm);
        InitializeTimers();
    }

    /// <summary>Picking a saved query loads and immediately runs it -- same as typing it and
    /// pressing Enter.</summary>
    partial void OnSelectedSavedQueryChanged(SavedQuery? value)
    {
        if (value is null) return;
        JqlSearch = value.Jql;
        _ = Refresh();
    }

    public ColumnVisibilityViewModel ColumnVisibility { get; set; }
}


public partial class ColumnVisibilityViewModel : AppVm
{
    private readonly MainVm _mainVm;
    private bool _suspendSave;

    public ObservableCollection<ColumnConfig> Columns { get; set; }

    public ColumnVisibilityViewModel(MainVm mainVm)
    {
        _mainVm = mainVm;

        // Key is what gets persisted; Header is display text and may be reworded freely.
        // Time-tracking columns grouped at the front: control the timer and see your own tracked
        // time together, see what Jira really has (total, then today by you) together, then send
        // it. Timer+Time and the two real-Jira numbers are each folded into one column/cell --
        // five separate time columns felt like too many side by side.
        Columns =
        [
            new(){ Key = "Timer",          Header = "Timer",           IsVisible = true },
            new(){ Key = "LoggedInJira",   Header = "Logged in Jira",  IsVisible = true },
            new(){ Key = "LogTime",        Header = "Log Time",        IsVisible = true },
            new(){ Key = "Summary",        Header = "Summary",         IsVisible = true },
            new(){ Key = "Key",            Header = "Key",             IsVisible = true },
            new(){ Key = "Status",         Header = "Status",          IsVisible = true },
            new(){ Key = "Assignee",       Header = "Assignee",        IsVisible = true },
            new(){ Key = "Created",        Header = "Created",         IsVisible = false },
            new(){ Key = "CreatedAgo",     Header = "Created Ago",     IsVisible = true },
            new(){ Key = "Creator",        Header = "Creator",         IsVisible = true },
            new(){ Key = "Priority",       Header = "Priority",        IsVisible = true },
            new(){ Key = "Reporter",       Header = "Reporter",        IsVisible = true },
        ];

        foreach (var column in Columns)
        {
            column.Owner = this;
        }

        Apply(mainVm.Configs?.HiddenTaskColumns);
    }

    /// <summary>Keys of the columns the user has hidden -- what gets written to configs.json.</summary>
    public string[] HiddenKeys => Columns.Where(a => !a.IsVisible).Select(a => a.Key).ToArray();

    /// <summary>Restores saved visibility without triggering a save for each column.</summary>
    public void Apply(string[]? hiddenKeys)
    {
        if (hiddenKeys is null) return;

        _suspendSave = true;
        try
        {
            var hidden = hiddenKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var column in Columns)
            {
                column.IsVisible = !hidden.Contains(column.Key);
            }
        }
        finally
        {
            _suspendSave = false;
        }
    }

    internal void ColumnToggled()
    {
        if (_suspendSave) return;
        _mainVm.SaveConfig();
    }
}

public partial class ColumnConfig : AppVm
{
    internal ColumnVisibilityViewModel? Owner { get; set; }

    public string Key { get; set; }
    public string Header { get; set; }

    [ObservableProperty]
    public partial bool IsVisible { get; set; }

    partial void OnIsVisibleChanged(bool value) => Owner?.ColumnToggled();
}
