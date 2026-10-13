using CommunityToolkit.Mvvm.Input;
using GitMyWay.Views;
using Svm.Common.JiraInCSharp.ApiObjects;
using Svm.Common.JiraInCSharp.ApiReqRes;
using System.Windows;

namespace GitMyWay.ViewModels;

public partial class TaskMainVm
{
    private bool _isRefreshing;

    [RelayCommand]
    private async Task GoToTaskUrl(object arg1, CancellationToken token)
    {
        if (SelectedTask is not null)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SelectedTask.IssuePageUrl)
            {
                UseShellExecute = true
            });
        }
    }

    [RelayCommand]
    private async Task Logout(object arg1, CancellationToken token)
    {
        JiraStopped();
    }

    [RelayCommand]
    private async Task RefreshTasks(object arg1, CancellationToken token)
    {
        await Refresh();
    }

    [RelayCommand]
    private void SaveQuery()
    {
        if (string.IsNullOrWhiteSpace(JqlSearch)) return;

        // Pre-fill with the currently-selected query's name -- saving under the same name is the
        // common "update this saved query" case; changing the name saves a new one instead.
        var name = TextPromptWindow.Ask("Save query", "Name for this query", SelectedSavedQuery?.Name ?? "");
        if (string.IsNullOrWhiteSpace(name)) return;

        var existing = SavedQueries.FirstOrDefault(q => q.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            existing.Jql = JqlSearch;
        }
        else
        {
            SavedQueries.Add(new() { Name = name, Jql = JqlSearch });
        }
        mainVm.SaveConfig();
    }

    private bool CanDeleteSavedQuery() => SelectedSavedQuery is not null;

    [RelayCommand(CanExecute = nameof(CanDeleteSavedQuery))]
    private void DeleteSavedQuery()
    {
        if (SelectedSavedQuery is null) return;
        SavedQueries.Remove(SelectedSavedQuery);
        SelectedSavedQuery = null;
        mainVm.SaveConfig();
    }

    [RelayCommand]
    private void ShowJqlHelp()
    {
        MessageBox.Show(
            "Jira Query Language (JQL) quick reference:\n\n" +
            "Fields:  project, assignee, reporter, status, priority, created, updated, summary, text\n\n" +
            "Operators:  =  !=  >  >=  <  <=  ~ (contains)  in (...)  not in (...)  is / is not\n\n" +
            "Functions:  currentUser()  now()  startOfDay()  startOfWeek()\n\n" +
            "Combine with AND / OR / NOT, and sort with ORDER BY <field> ASC|DESC.\n\n" +
            "Examples:\n" +
            "  assignee = currentUser() AND status != Done\n" +
            "  project = SLWEB AND created >= -7d ORDER BY created DESC\n" +
            "  text ~ \"login bug\"",
            "Query syntax", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public async Task Refresh()
    {
        // The window's Activated handler refreshes, so overlapping calls are easy to provoke by
        // alt-tabbing. Reconciling twice from two snapshots would only churn the grid.
        if (_isRefreshing) return;
        _isRefreshing = true;
        try
        {
            var s = await JiraApiCaller.Call(a => a.Search, new SearchRequest() { Jql = JqlSearch, Fields = ["status", "assignee", "summary", "creator", "created", "priority", "reporter", "timespent", "worklog"], MaxResults = 1000 });

            // Leave the current list alone on a failed query rather than blanking the grid.
            if (!s.IsOk || s.Issues is null) return;

            Merge(s.Issues);
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    /// <summary>
    /// Updates <see cref="DisplayTasks"/> in place rather than replacing it. Replacing the
    /// collection made the DataGrid drop the selected row and its scroll position every time the
    /// window regained focus.
    /// </summary>
    private void Merge(JiraIssue[] issues)
    {
        var existing = new Dictionary<string, DisplayTaskVm>();
        foreach (var task in DisplayTasks)
        {
            if (!string.IsNullOrEmpty(task.Id))
            {
                existing.TryAdd(task.Id, task);
            }
        }

        for (var i = 0; i < issues.Length; i++)
        {
            var issue = issues[i];

            DisplayTaskVm? task = null;
            if (!string.IsNullOrEmpty(issue.Id))
            {
                existing.TryGetValue(issue.Id, out task);
            }

            if (task is null)
            {
                task = new DisplayTaskVm();
                Apply(task, issue);
                ApplyPersistedState(task);
                DisplayTasks.Insert(i, task);
                continue;
            }

            Apply(task, issue);

            // Everything below index i is already in its final position, so the match is at or
            // after i and moving it cannot disturb what has been placed already.
            var currentIndex = DisplayTasks.IndexOf(task);
            if (currentIndex != i)
            {
                DisplayTasks.Move(currentIndex, i);
            }
        }

        // Anything past the incoming count is no longer returned by the query. Stop its timer
        // first -- otherwise a task that scrolls out of the JQL results keeps ticking invisibly
        // with no Stop button left to reach.
        while (DisplayTasks.Count > issues.Length)
        {
            var dropped = DisplayTasks[^1];
            StopIfRunningAndFlush(dropped);
            DisplayTasks.RemoveAt(DisplayTasks.Count - 1);
        }

        RecomputeTodayTotalLogged();
    }

    private void Apply(DisplayTaskVm task, JiraIssue issue)
    {
        task.Id = issue.Id;
        task.Key = issue.Key;
        task.IssuePageUrl = $"{JiraApiCaller.BaseUrl}/browse/{issue.Key}";
        task.Status = issue.Fields.Status;
        task.Summary = issue.Fields.Summary;
        task.Assignee = issue.Fields.Assignee;
        task.Created = issue.Fields.Created;
        task.RefreshCreatedAgo();
        task.Creator = issue.Fields.Creator;
        task.Priority = issue.Fields.Priority;
        task.Reporter = issue.Fields.Reporter;
        task.LoggedInJira = TimeSpan.FromSeconds(issue.Fields.Timespent ?? 0);
        task.LoggedTodayByMe = ComputeLoggedTodayByMe(issue);
    }

    /// <summary>
    /// Sums today's worklog entries authored by the current user. Jira's search endpoint returns
    /// at most one page of an issue's worklogs (confirmed: 20 by default, oldest first) -- for an
    /// issue with more than that many total entries, today's (the newest) could be on a page this
    /// never fetches. Not observed in practice here (max seen was 6), but a real limitation.
    /// </summary>
    private TimeSpan ComputeLoggedTodayByMe(JiraIssue issue)
    {
        var myName = JiraApiCaller.Myself?.Name;
        var worklogs = issue.Fields.Worklog?.Worklogs;
        if (myName is null || worklogs is null) return TimeSpan.Zero;

        var today = DateTime.Now.Date;
        var seconds = worklogs
            .Where(w => w.Author?.Name == myName && w.Started.Date == today)
            .Sum(w => (double)w.TimeSpentSeconds);
        return TimeSpan.FromSeconds(seconds);
    }
}
