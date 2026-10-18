using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AShort.Jira.Models;
using AShort.Jira.Services;
using Svm.Common.JiraInCSharp;
using Svm.Common.JiraInCSharp.ApiObjects;
using Svm.Common.JiraInCSharp.ApiReqRes;

namespace AShort.Jira.Core;

/// <summary>
/// Headless port of GitMyWay's Jira task view (TaskMainVm + TaskMainVm.Commands + Timers).
/// Owns credentials, the issue list, per-day time tracking, column visibility, saved queries,
/// and the real worklog send. Free of any UI dependency so the embedded web host can drive it.
/// </summary>
public class JiraManager : IDisposable
{
    private const string DefaultJql = "Assignee = currentUser() AND status not in (Done, Closed, Cancelled)";
    private const int MaxResults = 1000;

    // Column order is fixed; the key is what gets persisted, the header is display text.
    private static readonly (string Key, string Header)[] ColumnDefs =
    {
        ("Timer",        "Timer"),
        ("LoggedInJira", "Logged in Jira"),
        ("LogTime",      "Log Time"),
        ("Summary",      "Summary"),
        ("Key",          "Key"),
        ("Status",       "Status"),
        ("Assignee",     "Assignee"),
        ("Created",      "Created"),
        ("CreatedAgo",   "Created Ago"),
        ("Creator",      "Creator"),
        ("Priority",     "Priority"),
        ("Reporter",     "Reporter"),
    };

    private readonly object _lock = new object();
    private readonly JiraSettingsStore _store = new();
    private readonly JiraSettings _settings;

    private JiraApiCaller? _caller;
    private string _jqlSearch = DefaultJql;
    private readonly List<DisplayTask> _tasks = new();
    private readonly Dictionary<string, TimeEntry> _timeEntries = new();
    private readonly HashSet<string> _hiddenColumns = new(StringComparer.OrdinalIgnoreCase);

    private System.Threading.Timer? _tickTimer;

    private int _ticksSinceSave;
    private string _currentDay = string.Empty;
    private bool _isRefreshing;

    public JiraManager()
    {
        _settings = _store.Load();
        _jqlSearch = DefaultJql;

        if (_settings.HiddenTaskColumns is not null)
        {
            foreach (var key in _settings.HiddenTaskColumns) _hiddenColumns.Add(key);
        }

        _currentDay = TodayKey();
        foreach (var entry in _settings.TaskTimeEntries)
        {
            if (entry.Date != _currentDay) continue;
            _timeEntries[entry.TaskId] = entry;
        }

        _tickTimer = new System.Threading.Timer(_ => OnTick(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));

    }

    public bool IsLoggedIn => _caller?.IsOk ?? false;

    // --- Auth ---

    /// <summary>Tries the saved credentials; safe to call on startup.</summary>
    public async Task TryAutoLoginAsync()
    {
        var host = _settings.Host;
        var user = _settings.Username;
        var pass = JiraSettingsStore.Decrypt(_settings.EncryptedPassword);

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pass))
            return;

        await LoginInternalAsync(host!, user!, pass!, persist: false);
    }

    public async Task<bool> LoginAsync(string host, string username, string password)
    {
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return false;

        return await LoginInternalAsync(host, username, password, persist: true);
    }

    private async Task<bool> LoginInternalAsync(string host, string username, string password, bool persist)
    {
        var caller = await JiraApiCaller.Create(host, username, password);
        if (!caller.IsOk)
        {
            return false;
        }

        _caller = caller;

        if (persist)
        {
            _settings.Host = host;
            _settings.Username = username;
            _settings.EncryptedPassword = JiraSettingsStore.Encrypt(password);
            _store.Save(_settings);
        }

        await RefreshAsync();
        return true;
    }

    public void Logout()
    {
        _caller = null;
        lock (_lock) _tasks.Clear();
        StopAllTimers();
    }

    // --- Queries ---

    public string JqlSearch
    {
        get => _jqlSearch;
        set => _jqlSearch = value ?? string.Empty;
    }

    public async Task RefreshAsync()
    {
        if (_caller is null) return;

        // Overlapping refreshes would reconcile twice from two snapshots and churn the grid.
        lock (_lock)
        {
            if (_isRefreshing) return;
            _isRefreshing = true;
        }

        try
        {
            var s = await _caller.Call(a => a.Search, new SearchRequest
            {
                Jql = _jqlSearch,
                Fields = new[] { "status", "assignee", "summary", "creator", "created", "priority", "reporter", "timespent", "worklog" },
                MaxResults = MaxResults
            });

            if (!s.IsOk || s.Issues is null) return;

            await EnrichWorklogsAsync(s.Issues);
            Merge(s.Issues);
        }
        finally
        {
            lock (_lock) _isRefreshing = false;
        }
    }

    /// <summary>
    /// Search results embed only the first page of an issue's worklogs (oldest
    /// first, ~20 entries). On a busy issue today's entries fall on a later
    /// page, so "logged today by me" read as zero and the pending amount the
    /// Log button offered was far too large. For any issue whose embedded page
    /// does not cover its total, refetch the recent entries and replace it.
    /// </summary>
    private async Task EnrichWorklogsAsync(JiraIssue[] issues)
    {
        var caller = _caller;
        if (caller is null) return;

        // Start from yesterday so entries just after local midnight are included.
        var since = DateTime.Now.Date.AddDays(-1);

        foreach (var issue in issues)
        {
            var worklog = issue.Fields.Worklog;
            if (worklog is null || string.IsNullOrEmpty(issue.Key)) continue;

            // The embedded page already covers every entry - nothing to fetch.
            if (worklog.Worklogs is not null && worklog.Worklogs.Length >= worklog.Total) continue;

            var recent = await caller.GetWorklogsStartedAfterAsync(issue.Key, since);
            if (recent.Count == 0) continue;

            worklog.Worklogs = recent.ToArray();
            worklog.Total = recent.Count;
            worklog.MaxResults = recent.Count;
        }
    }

    private void Merge(JiraIssue[] issues)
    {
        lock (_lock)
        {
            var existing = new Dictionary<string, DisplayTask>();
            foreach (var t in _tasks)
            {
                if (!string.IsNullOrEmpty(t.Id)) existing.TryAdd(t.Id, t);
            }

            for (var i = 0; i < issues.Length; i++)
            {
                var issue = issues[i];

                DisplayTask? task = null;
                if (!string.IsNullOrEmpty(issue.Id)) existing.TryGetValue(issue.Id, out task);

                if (task is null)
                {
                    task = new DisplayTask();
                    Apply(task, issue);
                    ApplyPersistedState(task);
                    _tasks.Insert(i, task);
                    continue;
                }

                Apply(task, issue);

                var currentIndex = _tasks.IndexOf(task);
                if (currentIndex != i)
                {
                    // List<T> has no Move (that is ObservableCollection); emulate it.
                    _tasks.RemoveAt(currentIndex);
                    _tasks.Insert(i, task);
                }

            }

            // Anything past the incoming count is no longer returned. Stop its timer first, so a
            // task that scrolls out of the JQL results doesn't keep ticking invisibly.
            while (_tasks.Count > issues.Length)
            {
                var dropped = _tasks[^1];
                StopIfRunningAndFlush(dropped);
                _tasks.RemoveAt(_tasks.Count - 1);
            }
        }
    }

    private void Apply(DisplayTask task, JiraIssue issue)
    {
        task.Id = issue.Id;
        task.Key = issue.Key;
        task.IssuePageUrl = $"{_caller!.BaseUrl}/browse/{issue.Key}";
        task.Status = issue.Fields.Status?.Name;
        task.Summary = issue.Fields.Summary;
        task.Assignee = issue.Fields.Assignee?.DisplayName;
        task.Created = issue.Fields.Created;
        task.Creator = issue.Fields.Creator?.DisplayName;
        task.Priority = issue.Fields.Priority?.Name;
        task.Reporter = issue.Fields.Reporter?.DisplayName;
        task.LoggedInJira = TimeSpan.FromSeconds(issue.Fields.Timespent ?? 0);
        task.LoggedTodayByMe = ComputeLoggedTodayByMe(issue);
    }

    /// <summary>
    /// Sums today's worklog entries authored by the current user. Jira's search endpoint returns
    /// at most one page of an issue's worklogs (oldest first); for an issue with more entries than
    /// that, today's (newest) could fall on a page this never fetches. Same limitation as GitMyWay.
    /// </summary>
    private TimeSpan ComputeLoggedTodayByMe(JiraIssue issue)
    {
        var myName = _caller?.Myself?.Name;
        var worklogs = issue.Fields.Worklog?.Worklogs;
        if (myName is null || worklogs is null) return TimeSpan.Zero;

        var today = DateTime.Now.Date;
        var seconds = worklogs
            .Where(w => w.Author?.Name == myName && w.Started.Date == today)
            .Sum(w => (double)w.TimeSpentSeconds);
        return TimeSpan.FromSeconds(seconds);
    }

    // --- Time tracking ---

    private void ApplyPersistedState(DisplayTask task)
    {
        if (_timeEntries.TryGetValue(task.Id, out var entry))
        {
            task.Timed = TimeSpan.FromSeconds(ComputeElapsedSeconds(entry));
            task.IsTimerRunning = entry.IsRunning;
        }
    }

    public void ToggleTimer(string taskId)
    {
        lock (_lock)
        {
            var entry = GetOrCreateEntry(taskId);
            if (entry.IsRunning)
            {
                FlushEntry(entry);
                entry.IsRunning = false;
                entry.RunningSinceUtc = null;
            }
            else
            {
                // Only one task's timer may run at a time.
                StopAllRunningExcept(taskId);
                entry.IsRunning = true;
                entry.RunningSinceUtc = DateTime.UtcNow;
            }

            var task = _tasks.FirstOrDefault(t => t.Id == taskId);
            if (task is not null) task.IsTimerRunning = entry.IsRunning;
        }

        PersistNow();
    }

    private void StopAllRunningExcept(string taskId)
    {
        foreach (var (otherId, entry) in _timeEntries)
        {
            if (otherId == taskId || !entry.IsRunning) continue;

            FlushEntry(entry);
            entry.IsRunning = false;
            entry.RunningSinceUtc = null;

            var otherTask = _tasks.FirstOrDefault(t => t.Id == otherId);
            if (otherTask is not null) otherTask.IsTimerRunning = false;
        }
    }

    private void StopAllTimers()
    {
        lock (_lock)
        {
            foreach (var entry in _timeEntries.Values)
            {
                if (!entry.IsRunning) continue;
                FlushEntry(entry);
                entry.IsRunning = false;
                entry.RunningSinceUtc = null;
            }
        }

        PersistNow();
    }

    private void FlushRunning(DisplayTask task)
    {
        if (_timeEntries.TryGetValue(task.Id, out var entry))
        {
            FlushEntry(entry);
            task.Timed = TimeSpan.FromSeconds(entry.ElapsedSeconds);
        }
    }

    private void StopIfRunningAndFlush(DisplayTask task)
    {
        if (_timeEntries.TryGetValue(task.Id, out var entry) && entry.IsRunning)
        {
            FlushEntry(entry);
            entry.IsRunning = false;
            entry.RunningSinceUtc = null;
            PersistNow();
        }
    }

    /// <summary>Posts a real worklog entry to Jira (the GitMyWay placeholder, now implemented).</summary>
    public async Task<(bool Ok, string Message)> LogTimeAsync(string taskId, string description)
    {
        if (_caller is null) return (false, "Not logged in.");

        DisplayTask? task;
        TimeSpan pending;

        lock (_lock)
        {
            task = _tasks.FirstOrDefault(t => t.Id == taskId);
            if (task is null) return (false, "Task not found.");

            // Bring Timed up to the current second first.
            FlushRunning(task);
            pending = task.Timed - task.LoggedTodayByMe;
        }

        // Jira records time in whole minutes; anything below a minute is not
        // representable there, so drop the remainder instead of posting it.
        var minutes = (int)Math.Floor(pending.TotalMinutes);
        if (minutes <= 0)
            return (false, "Less than a minute of unlogged time - nothing to log yet.");

        var logged = TimeSpan.FromMinutes(minutes);
        var res = await _caller.AddWorklogAsync(task.Key, minutes * 60, description ?? string.Empty, DateTime.Now);

        if (!res.IsOk)
            return (false, $"Jira rejected the worklog ({res.HttpStatusCode}).");

        // Read it back so LoggedTodayByMe (and therefore the pending amount) reflects reality.
        await RefreshAsync();
        return (true, $"Logged {DurationFormat.Format(logged)} to {task.Key}.");
    }

    private void OnTick()
    {
        var today = TodayKey();
        if (today != _currentDay)
        {
            StopForDayRollover();
            _currentDay = today;
        }

        var anyRunning = false;
        lock (_lock)
        {
            foreach (var task in _tasks)
            {
                if (_timeEntries.TryGetValue(task.Id, out var entry) && entry.IsRunning)
                {
                    anyRunning = true;
                    task.Timed = TimeSpan.FromSeconds(ComputeElapsedSeconds(entry));
                }
            }
        }

        if (anyRunning && ++_ticksSinceSave >= 60)
        {
            _ticksSinceSave = 0;
            PersistNow();
        }
    }

    private void StopForDayRollover()
    {
        lock (_lock)
        {
            foreach (var (taskId, entry) in _timeEntries.ToList())
            {
                if (entry.IsRunning)
                {
                    FlushEntry(entry);
                    entry.IsRunning = false;
                    entry.RunningSinceUtc = null;

                    var task = _tasks.FirstOrDefault(t => t.Id == taskId);
                    if (task is not null) task.IsTimerRunning = false;
                }

                _timeEntries.Remove(taskId);
            }
        }

        PersistNow();
    }

    private static double ComputeElapsedSeconds(TimeEntry entry) =>
        entry.ElapsedSeconds + (entry.IsRunning && entry.RunningSinceUtc is DateTime since ? (DateTime.UtcNow - since).TotalSeconds : 0);

    private TimeEntry GetOrCreateEntry(string taskId)
    {
        if (!_timeEntries.TryGetValue(taskId, out var entry))
        {
            entry = new TimeEntry { TaskId = taskId, Date = TodayKey() };
            _timeEntries[taskId] = entry;
        }
        return entry;
    }

    private static void FlushEntry(TimeEntry entry)
    {
        if (entry.RunningSinceUtc is DateTime since)
        {
            entry.ElapsedSeconds += (DateTime.UtcNow - since).TotalSeconds;
            entry.RunningSinceUtc = DateTime.UtcNow;
        }
    }

    // --- Saved queries ---

    public void SaveQuery(string name, string jql)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(jql)) return;

        lock (_lock)
        {
            var existing = _settings.SavedQueries.FirstOrDefault(q => q.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) existing.Jql = jql;
            else _settings.SavedQueries.Add(new SavedQuery { Name = name, Jql = jql });
        }

        _store.Save(_settings);
    }

    public void DeleteQuery(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;

        lock (_lock)
        {
            _settings.SavedQueries.RemoveAll(q => q.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        _store.Save(_settings);
    }

    // --- Column visibility ---

    public void SetColumnVisible(string key, bool visible)
    {
        lock (_lock)
        {
            if (visible) _hiddenColumns.Remove(key);
            else _hiddenColumns.Add(key);

            _settings.HiddenTaskColumns = _hiddenColumns.ToArray();
        }

        _store.Save(_settings);
    }

    // --- Persistence & state ---

    private void PersistNow()
    {
        lock (_lock)
        {
            var today = TodayKey();
            _settings.TaskTimeEntries = _timeEntries.Values.Where(e => e.Date == today).ToList();
        }

        _store.Save(_settings);
    }

    private static string TodayKey() => DateTime.Now.ToString("yyyy-MM-dd");

    /// <summary>Builds the full snapshot the web UI renders.</summary>
    public object GetState()
    {
        lock (_lock)
        {
            var tasks = _tasks.Select(t =>
            {
                // Jira only accepts whole minutes, so the offerable amount is
                // floored to a minute. Leftover seconds stay local and are never
                // shown as something the button can log.
                var pending = t.Timed - t.LoggedTodayByMe;
                var pendingClamped = TimeSpan.FromMinutes(Math.Floor(Math.Max(0, pending.TotalMinutes)));

                return new
                {
                    id = t.Id,
                    key = t.Key,
                    issuePageUrl = t.IssuePageUrl,
                    summary = t.Summary,
                    status = t.Status,
                    assignee = t.Assignee,
                    created = t.Created,
                    // createdAgo is derived client-side: it changes every second and
                    // would otherwise make this payload differ on every poll.
                    creator = t.Creator,
                    priority = t.Priority,
                    reporter = t.Reporter,
                    isTimerRunning = t.IsTimerRunning,
                    timedSeconds = (long)t.Timed.TotalSeconds,
                    timedLabel = DurationFormat.Format(t.Timed),
                    loggedTodayByMeSeconds = (long)t.LoggedTodayByMe.TotalSeconds,
                    loggedInJiraSeconds = (long)t.LoggedInJira.TotalSeconds,
                    jiraLoggedSummary = $"{DurationFormat.Format(t.LoggedTodayByMe)} / {DurationFormat.Format(t.LoggedInJira)}",
                    pendingSeconds = (long)pendingClamped.TotalSeconds,
                    logButtonLabel = DurationFormat.Format(pendingClamped),
                    canLogTime = pendingClamped >= TimeSpan.FromMinutes(1)
                };
            }).ToList();

            var columns = ColumnDefs.Select(c => new
            {
                key = c.Key,
                header = c.Header,
                visible = !_hiddenColumns.Contains(c.Key)
            }).ToList();

            var totalElapsed = TimeSpan.FromSeconds(_timeEntries.Values.Sum(ComputeElapsedSeconds));
            var totalLogged = TimeSpan.FromSeconds(_tasks.Sum(t => t.LoggedTodayByMe.TotalSeconds));

            return new
            {
                loggedIn = IsLoggedIn,
                jiraUser = _caller?.Myself?.DisplayName,
                host = _settings.Host,
                username = _settings.Username,
                hasSavedPassword = !string.IsNullOrEmpty(_settings.EncryptedPassword),
                jqlSearch = _jqlSearch,
                tasks,
                columns,
                savedQueries = _settings.SavedQueries.Select(q => new { name = q.Name, jql = q.Jql }).ToList(),
                // Numeric forms let the UI keep the totals ticking locally;
                // the formatted strings remain for first paint.
                todayTotalElapsedSeconds = (long)totalElapsed.TotalSeconds,
                todayTotalLoggedSeconds = (long)totalLogged.TotalSeconds,
                todayTotalElapsed = DurationFormat.Format(totalElapsed),
                todayTotalLogged = DurationFormat.Format(totalLogged)
            };
        }
    }

    public void Dispose()
    {
        _tickTimer?.Dispose();
        _tickTimer = null;
    }

    private sealed class DisplayTask
    {
        public string Id = string.Empty;
        public string Key = string.Empty;
        public string IssuePageUrl = string.Empty;
        public string? Summary;
        public string? Status;
        public string? Assignee;
        public DateTime? Created;
        public string? Creator;
        public string? Priority;
        public string? Reporter;
        public TimeSpan Timed;
        public TimeSpan LoggedInJira;
        public TimeSpan LoggedTodayByMe;
        public bool IsTimerRunning;
    }
}
