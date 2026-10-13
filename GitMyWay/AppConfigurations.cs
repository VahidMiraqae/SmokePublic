using GitMyWay.ViewModels;
using Svm.Common;
using System.Text.Json.Serialization;

namespace GitMyWay;

public class AppConfigurations
{
    public static string ConfigFilename { get; } = "configs.json";

    public RepoConfig[] Repos { get; set; } = [];
    public string JiraUsername { get; set; }
    public string JiraPassword { get; set; }
    [JsonIgnore]
    public bool IsJiraConfiged => !string.IsNullOrWhiteSpace(JiraPassword) && !string.IsNullOrWhiteSpace(JiraUsername);
    public string JiraHost { get; set; }

    /// <summary>
    /// Keys of Jira task-grid columns the user has hidden. Null means the user has never chosen,
    /// so the built-in defaults apply; an empty array means they explicitly showed every column.
    /// </summary>
    public string[]? HiddenTaskColumns { get; set; }

    /// <summary>
    /// Per-task time tracking, always for "today" only -- anything not dated today is dropped
    /// rather than carried forward, which is what makes the timers reset daily.
    /// </summary>
    public TaskTimeEntry[] TaskTimeEntries { get; set; } = [];

    /// <summary>Named JQL queries saved from the Jira grid's toolbar, global across every repo.</summary>
    public SavedQuery[] SavedQueries { get; set; } = [];

    /// <summary>
    /// Last known main-window position/size, restored on startup. Null until the window has been
    /// closed at least once. <see cref="WindowMaximized"/> is tracked separately since a maximized
    /// window's Left/Top/Width/Height reflect the full screen, not what to restore to.
    /// </summary>
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    public static AppConfigurations Load(MainVm mainVm)
    {
        if (!ConfigFilename.FileExist())
        {
            return Save(mainVm);
        }
        else
        {
            var configs = ConfigFilename.FromJsonFile<AppConfigurations>()!;
            return configs;
        }
    }

    public static AppConfigurations Save(MainVm mainVm)
    {
        var config = new AppConfigurations()
        {
            Repos = mainVm.RepoCollection.Repos.OfType<GitRepoVm>().Where(a => !string.IsNullOrWhiteSpace(a.RepositoryDir)).Select(a =>
            {
                return new RepoConfig()
                {
                    RepositoryDir = a.RepositoryDir,
                    DeveloperName = a.DeveloperName,
                    PinnedBranches = a.PinnedBranches?.StringJoin(","),
                    LastMergeRequestTargetBranch = a.LastMergeRequestTargetBranch,
                    DisplayName = a.CustomName,
                };
            }).ToArray(),
            JiraUsername = mainVm.TaskMainVm?.JiraApiCaller.Username,
            JiraPassword = mainVm.TaskMainVm?.JiraApiCaller.Password,
            JiraHost = mainVm.Configs.JiraHost,
            // Keep the saved choice when there is no task view to read it from (not logged in yet).
            HiddenTaskColumns = mainVm.TaskMainVm?.ColumnVisibility.HiddenKeys
                                ?? mainVm.Configs.HiddenTaskColumns,
            TaskTimeEntries = mainVm.TaskMainVm?.GetTimeEntriesForSave()
                                ?? mainVm.Configs.TaskTimeEntries,
            SavedQueries = mainVm.TaskMainVm?.SavedQueries.ToArray()
                                ?? mainVm.Configs.SavedQueries,
            // No live view model owns the window's own bounds -- MainWindow's code-behind writes
            // these directly onto mainVm.Configs on close, and this just passes them through.
            WindowLeft = mainVm.Configs.WindowLeft,
            WindowTop = mainVm.Configs.WindowTop,
            WindowWidth = mainVm.Configs.WindowWidth,
            WindowHeight = mainVm.Configs.WindowHeight,
            WindowMaximized = mainVm.Configs.WindowMaximized,
        };

        config.ToJsonIndented().WriteToFile(ConfigFilename);
        return config;
    }
}

public class RepoConfig
{
    public string RepositoryDir { get; set; }
    public string PinnedBranches { get; set; }
    public string DeveloperName { get; set; }
    public string? LastMergeRequestTargetBranch { get; set; }

    /// <summary>User-chosen tab name. Null means "use the repository folder's name" -- the default
    /// the tab shows until it's renamed.</summary>
    public string? DisplayName { get; set; }
}

/// <summary>
/// A day's worth of tracked time for one Jira task. <see cref="IsRunning"/> and
/// <see cref="RunningSinceUtc"/> are persisted and trusted across a restart -- a timer left
/// running when the app closes keeps counting the wall-clock time it was closed, the same as a
/// stopwatch left running (see TaskMainVm.Timers.cs). Rolling over to a new day is the only thing
/// that force-stops a still-running timer.
/// </summary>
public class TaskTimeEntry
{
    public string TaskId { get; set; } = "";

    /// <summary>Local date, "yyyy-MM-dd". Anything not matching today gets dropped on load.</summary>
    public string Date { get; set; } = "";

    /// <summary>App-local daily stopwatch total. What's "logged" is read fresh from Jira instead
    /// of tracked here -- see DisplayTaskVm.LoggedInJira/LoggedTodayByMe.</summary>
    public double ElapsedSeconds { get; set; }

    public bool IsRunning { get; set; }

    public DateTime? RunningSinceUtc { get; set; }
}

/// <summary>A JQL query saved under a friendly name for quick reuse from the Jira grid's toolbar.</summary>
public class SavedQuery
{
    public string Name { get; set; } = "";
    public string Jql { get; set; } = "";
}