using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitMyWay.Converters;
using GitMyWay.Views;
using Svm.Common.JiraInCSharp.ApiObjects;
using System.Windows;

namespace GitMyWay.ViewModels;

public partial class DisplayTaskVm : AppVm
{
    /// <summary>Set by <see cref="TaskMainVm"/> when the task is first seen; owns the real timer state.</summary>
    internal TaskMainVm? Owner { get; set; }

    [ObservableProperty]
    public partial string IssuePageUrl { get; set; }

    [ObservableProperty]
    public partial string Id { get; set; }

    /// <summary>Total time tracked today for this task, ticking live while the timer runs. App-local only.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LogTimeCommand))]
    public partial TimeSpan Timed { get; set; }

    /// <summary>Real total logged on this issue in Jira (any user, all time) -- Jira's own "timespent".</summary>
    [ObservableProperty]
    public partial TimeSpan LoggedInJira { get; set; }

    /// <summary>Real time logged today specifically by the current user, summed from Jira's worklog entries.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LogTimeCommand))]
    public partial TimeSpan LoggedTodayByMe { get; set; }

    [ObservableProperty]
    public partial bool IsTimerRunning { get; set; }

    [ObservableProperty]
    public partial string? Summary { get; set; }

    [ObservableProperty]
    public partial IssueStatus? Status { get; set; }

    [ObservableProperty]
    public partial JiraUser? Assignee { get; set; }

    [ObservableProperty]
    public partial string Key { get; set; }

    [ObservableProperty]
    public partial DateTime? Created { get; set; }

    [ObservableProperty]
    public partial JiraUser? Creator { get; set; }

    [ObservableProperty]
    public partial PriorityField? Priority { get; set; }

    [ObservableProperty]
    public partial JiraUser? Reporter { get; set; }

    /// <summary>
    /// "2h 3m ago" / "1d 5h ago" -- a real 24-hour calendar day, unlike the tracked-time columns'
    /// 8-hour work day, since this is a wall-clock "when was this" display, not a work-duration
    /// one. Computed fresh rather than live-ticking: Created itself never changes value across a
    /// refresh, so its own change notification wouldn't fire on a no-op refresh -- Apply() in
    /// TaskMainVm.Commands.cs calls RefreshCreatedAgo() explicitly on every refresh instead.
    /// </summary>
    public string CreatedAgo => Created is DateTime created ? DurationFormat.FormatAgo(created) : "";

    internal void RefreshCreatedAgo() => OnPropertyChanged(nameof(CreatedAgo));

    /// <summary>
    /// What Log Time would send right now: today's tracked time minus whatever Jira already
    /// really shows as logged today by you (through any means -- this app or Jira's own UI).
    /// </summary>
    public TimeSpan PendingToLog => Timed - LoggedTodayByMe;

    public string TimerButtonLabel => IsTimerRunning ? "Stop" : "Start";

    /// <summary>Both real Jira numbers in one cell -- today by you, then the total ever logged.</summary>
    public string JiraLoggedSummary => $"{FormatDuration(LoggedTodayByMe)} / {FormatDuration(LoggedInJira)}";

    // Clamped: a negative PendingToLog (you've already logged as much or more than you've
    // tracked today) must not render as a naked absolute value like "0d 0h 30m 0s" -- that reads
    // as a positive claimable amount even though the button is correctly disabled either way.
    // No "Log" prefix -- the button carries its own icon now to indicate the action.
    public string LogButtonLabel => FormatDuration(PendingToLog > TimeSpan.Zero ? PendingToLog : TimeSpan.Zero);

    partial void OnTimedChanged(TimeSpan value)
    {
        OnPropertyChanged(nameof(PendingToLog));
        OnPropertyChanged(nameof(LogButtonLabel));
    }

    partial void OnLoggedInJiraChanged(TimeSpan value) => OnPropertyChanged(nameof(JiraLoggedSummary));

    partial void OnLoggedTodayByMeChanged(TimeSpan value)
    {
        OnPropertyChanged(nameof(PendingToLog));
        OnPropertyChanged(nameof(LogButtonLabel));
        OnPropertyChanged(nameof(JiraLoggedSummary));
    }

    partial void OnIsTimerRunningChanged(bool value) => OnPropertyChanged(nameof(TimerButtonLabel));

    [RelayCommand]
    private void ToggleTimer() => Owner?.ToggleTimer(this);

    [RelayCommand(CanExecute = nameof(CanLogTime))]
    private void LogTime()
    {
        if (Owner is null) return;

        // Bring Timed up to the current second first -- otherwise logging while the timer is
        // still running would miss whatever's ticked since the last per-second update.
        Owner.FlushRunning(this);

        var pending = PendingToLog;
        if (pending <= TimeSpan.Zero)
        {
            MessageBox.Show("There is no unlogged time for this task yet.", "Log time", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var description = TextPromptWindow.Ask("Log time", $"Description for {FormatDuration(pending)} on {Key}");
        if (string.IsNullOrWhiteSpace(description)) return;

        // Real logging is intentionally not implemented -- LoggedTodayByMe is read from Jira, so
        // it (and therefore PendingToLog) will only change once a real send happens and the next
        // refresh reads it back. This confirmation is the only feedback for now.
        MessageBox.Show(
            $"Logged {FormatDuration(pending)} to {Key}.\n\nDescription: {description}\n\n" +
            "This is a placeholder -- nothing was actually sent to Jira yet.",
            "Time logged", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private bool CanLogTime() => PendingToLog > TimeSpan.Zero;

    private static string FormatDuration(TimeSpan t) => DurationFormat.Format(t);
}
