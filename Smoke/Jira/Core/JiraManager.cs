using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Smoke.Jira.Models;
using Smoke.Jira.Services;
using Smoke.Common.JiraInCSharp;
using Smoke.Common.JiraInCSharp.ApiObjects;
using Smoke.Common.JiraInCSharp.ApiReqRes;

namespace Smoke.Jira.Core;

/// <summary>
/// Headless port of GitMyWay's Jira task view (TaskMainVm + TaskMainVm.Commands + Timers).
/// Owns credentials, the issue list, per-day time tracking, column visibility, saved queries,
/// and the real worklog send. Free of any UI dependency so the embedded web host can drive it.
/// </summary>
public class JiraManager : IDisposable
{
    private const string DefaultJql = "Assignee = currentUser() AND status not in (Done, Closed, Cancelled)";
    private const int MaxResults = 1000;

    // Bump when new columns are appended, so existing users get them hidden
    // rather than having the grid suddenly widen.
    private const int CurrentColumnDefaultsVersion = 1;

    // Columns added after the original set start hidden on first run.
    private static readonly HashSet<string> ColumnsAddedInV1 = new(StringComparer.OrdinalIgnoreCase)
    {
        "IssueType", "Project", "Updated", "DueDate", "Resolution", "ResolutionDate",
        "Labels", "Components", "Versions", "FixVersions", "OriginalEstimate",
        "RemainingEstimate", "Attachments", "Comments", "Watches", "Votes", "Progress",
        "LastViewed", "Subtasks", "IssueLinks",
    };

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
        ("Creator",      "Creator"),
        ("Priority",     "Priority"),
        ("Reporter",     "Reporter"),
        ("IssueType",    "Type"),
        ("Project",      "Project"),
        ("Updated",      "Updated"),
        ("DueDate",      "Due"),
        ("Resolution",   "Resolution"),
        ("ResolutionDate", "Resolved"),
        ("Labels",       "Labels"),
        ("Components",   "Components"),
        ("Versions",     "Versions"),
        ("FixVersions",  "Fix Versions"),
        ("OriginalEstimate",  "Original Estimate"),
        ("RemainingEstimate", "Remaining"),
        ("Attachments",  "Attachments"),
        ("Comments",     "Comments"),
        ("Watches",      "Watchers"),
        ("Votes",        "Votes"),
        ("Progress",     "Progress"),
        ("LastViewed",   "Last Viewed"),
        ("Subtasks",     "Subtasks"),
        ("IssueLinks",   "Links"),
        // Instance-specific people pickers, addressed by their Jira field ids.
        ("Reviewer",     "Reviewer"),
        ("Developer",    "Developer"),
    };

    // Custom field ids that are always offered as columns, independent of the
    // discovered catalog. Jira exposes these as customfield_NNNNN.
    private const string ReviewerFieldId = "customfield_11201";
    private const string DeveloperFieldId = "customfield_10804";

    private readonly object _lock = new object();
    private readonly JiraSettingsStore _store = new();
    private readonly JiraSettings _settings;

    private volatile JiraApiCaller? _caller;
    private readonly HashSet<string> _loggingTaskIds = new();
    private string _jqlSearch = DefaultJql;
    private readonly List<DisplayTask> _tasks = new();
    private readonly Dictionary<string, TimeEntry> _timeEntries = new();

    // Tasks whose timer is running but which dropped out of the current JQL
    // results (a filter change, say). They keep ticking -- a filter must not
    // silently end the user's work session -- and are surfaced separately so the
    // UI can pin them at the bottom of the page.
    private readonly Dictionary<string, DisplayTask> _detachedRunning = new();
    private readonly HashSet<string> _hiddenColumns = new(StringComparer.OrdinalIgnoreCase);

    // Tickets the user pinned, in pin order. Ids decide the order; the row data
    // comes from the current results when they still contain it, otherwise from
    // _pinnedTasks, a snapshot that keeps a pinned ticket visible at the bottom
    // even when the JQL no longer returns it.
    private readonly List<string> _pinnedTaskIds = new();
    private readonly Dictionary<string, DisplayTask> _pinnedTasks = new();

    // Column key to display-variant index. Nullable-safe: an older settings file
    // may carry an explicit null.
    private readonly Dictionary<string, int> _columnViews =
        new(StringComparer.OrdinalIgnoreCase);

    private System.Threading.Timer? _tickTimer;

    private int _ticksSinceSave;
    private string _currentDay = string.Empty;
    // Finished days still inside the retention window, so a recent day can be viewed and
    // corrected. Entries of today live in _timeEntries as before.
    private const int PastDaysKept = 14;
    private readonly List<TimeEntry> _pastEntries = new();
    // Held while a refresh runs. A post-write refresh waits on it (bounded by the HTTP timeout) instead of being dropped.
    private readonly System.Threading.SemaphoreSlim _refreshGate = new(1, 1);
    // The last refresh failure shown to the user, cleared by the next good one.
    // Kind is "jql" (Jira rejected the query), "auth" (session lost) or "network".
    private string? _refreshError;
    private string? _refreshErrorKind;
    // When the rows last came from Jira; the UI compares it with the auto-refresh interval.
    private DateTime? _lastRefreshOkUtc;
    // Last attempt, success or not: the UI's auto-refresh uses it so a failing Jira is not hammered.
    private DateTime? _lastRefreshTryUtc;
    [ThreadStatic] private static bool _rejectingTypedQuery;

    public JiraManager()
    {
        _settings = _store.Load();
        _jqlSearch = string.IsNullOrWhiteSpace(_settings.JqlSearch) ? DefaultJql : _settings.JqlSearch!;

        if (_settings.HiddenTaskColumns is not null)
        {
            foreach (var key in _settings.HiddenTaskColumns) _hiddenColumns.Add(key);
        }

        // Existing users get the newly added columns hidden rather than having
        // the grid suddenly widen. Runs once; later choices are theirs.
        if (_settings.ColumnDefaultsVersion < CurrentColumnDefaultsVersion)
        {
            foreach (var key in ColumnsAddedInV1) _hiddenColumns.Add(key);
            _settings.ColumnDefaultsVersion = CurrentColumnDefaultsVersion;
            _settings.HiddenTaskColumns = _hiddenColumns.ToArray();
            _store.Save(_settings);
        }

        if (_settings.ColumnViews is not null)
        {
            foreach (var (key, view) in _settings.ColumnViews) _columnViews[key] = view;
        }

        if (_settings.PinnedTaskIds is not null)
        {
            foreach (var id in _settings.PinnedTaskIds)
            {
                if (!string.IsNullOrWhiteSpace(id)) _pinnedTaskIds.Add(id);
            }
        }

        // Seed the rows the pins point at, so the bottom bar has something to draw before
        // the first refresh brings those tickets back (issue #38).
        foreach (var p in _settings.PinnedTasks)
        {
            if (string.IsNullOrWhiteSpace(p.Id) || _pinnedTasks.ContainsKey(p.Id)) continue;
            _pinnedTasks[p.Id] = new DisplayTask
            {
                Id = p.Id,
                Key = p.Key ?? string.Empty,
                Summary = p.Summary,
                IssuePageUrl = string.IsNullOrEmpty(p.Key) ? string.Empty : $"{_caller?.BaseUrl}/browse/{p.Key}",
            };
        }

        _currentDay = TodayKey();
        foreach (var entry in _settings.TaskTimeEntries)
        {
            if (entry.Date == _currentDay) { _timeEntries[entry.TaskId] = entry; continue; }
            // Older files may hold earlier days; keep the recent ones, drop the rest.
            if (string.CompareOrdinal(entry.Date, PastCutoff()) >= 0 && string.CompareOrdinal(entry.Date, _currentDay) < 0)
                _pastEntries.Add(entry);
        }

        _tickTimer = new System.Threading.Timer(_ => OnTick(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));

    }

    public bool IsLoggedIn => _caller?.IsOk ?? false;

    public string? Host => _settings.Host;

    /// <summary>One issue by its key, in the search or not. Null when Jira does not show it.</summary>
    public async Task<JiraIssue?> GetIssueAsync(string key, params string[] fields) =>
        _caller is { IsOk: true } caller ? await caller.GetIssueAsync(key, fields) : null;

    /// <summary>The first issues any query finds. Leaves the page's own search alone.</summary>
    public async Task<IReadOnlyList<JiraIssue>> SearchAsync(string jql, int max, params string[] fields)
    {
        if (_caller is not { IsOk: true } caller) return [];
        var found = await caller.Call(a => a.Search, new SearchRequest { Jql = jql, Fields = fields, MaxResults = max });
        return found.IsOk && found.Issues is not null ? found.Issues : throw new InvalidOperationException($"Jira search failed: {found.ErrorText()}");
    }

    /// <summary>Adds a comment to an issue; returns why it was not added, or null when it was.</summary>
    public async Task<string?> AddCommentAsync(string key, string text) =>
        _caller is { IsOk: true } caller ? await caller.AddCommentAsync(key, text) : "Log in on the Jira page first.";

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

        // Seed the colour palette the first time this host is connected. A new
        // host replaces the palette so statuses/priorities from another instance
        // do not linger.
        if (!string.Equals(_settings.ColorPaletteHost, host, StringComparison.OrdinalIgnoreCase))
        {
            // Drop the previous host's palette first. If seeding then fails, the
            // new host falls back to category colours instead of inheriting
            // colours that belong to another instance's status names.
            lock (_lock)
            {
                _settings.StatusColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                _settings.PriorityColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }

            await SeedColorPaletteAsync(host);
            await SeedCustomFieldsAsync();
        }
        else if ((_settings.CustomFields?.Count ?? 0) == 0 || CustomFieldsAreStale())
        {
            // Backfills the catalog for users who were already logged in when this feature
            // arrived, and refetches it about once a day so newly added Jira fields appear.
            // The seeder bails on an empty metadata response, keeping this idempotent and safe.
            await SeedCustomFieldsAsync();
        }

        if (persist)
        {
            _settings.Host = host;
            _settings.Username = username;
            _settings.EncryptedPassword = JiraSettingsStore.Encrypt(password);
            SaveSettingsLocked();
        }

        await RefreshAsync();
        return true;
    }

    // Category-based defaults: a status starts at its category's colour and the
    // user repaints individual entries. Priorities get a fixed scale by rank.
    private static string DefaultStatusColor(string categoryKey) => categoryKey switch
    {
        "done" => "#16a34a",          // green
        "indeterminate" => "#2563eb", // blue
        "new" => "#6b7280",           // gray
        _ => "#6b7280",
    };

    private static readonly string[] PriorityScale =
    {
        "#b91c1c", // highest
        "#dc2626",
        "#ea580c",
        "#d97706",
        "#ca8a04",
        "#65a30d",
        "#0891b2",
        "#0284c7",
        "#4f46e5",
        "#7c3aed",
        "#6b7280",
    };

    /// <summary>Fetches this host's statuses and priorities and stores a default
    /// palette for them, replacing any palette from a different host.</summary>
    private async Task SeedColorPaletteAsync(string host)
    {
        var caller = _caller;
        if (caller is null) return;

        try
        {
            var statuses = await caller.GetStatusesAsync();
            var priorities = await caller.GetPrioritiesAsync();

            // No data means we could not reach the metadata endpoints; leave the
            // current palette alone so a transient failure cannot wipe it.
            if (statuses.Count == 0 && priorities.Count == 0) return;

            // Each map is replaced only when its own fetch produced data, so a
            // partial failure cannot blank the half that did succeed.
            var statusColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in statuses)
            {
                statusColors[s.Name] = DefaultStatusColor(s.Key);
            }

            var priorityColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < priorities.Count; i++)
            {
                priorityColors[priorities[i]] = PriorityScale[Math.Min(i, PriorityScale.Length - 1)];
            }

            lock (_lock)
            {
                if (statuses.Count > 0) _settings.StatusColors = statusColors;
                if (priorities.Count > 0) _settings.PriorityColors = priorityColors;
                _settings.ColorPaletteHost = host;
            }

            SaveSettingsLocked();
        }
        catch
        {
            // Best effort; the grid falls back to category colours.
        }
    }

    /// <summary>Matches #rgb and #rrggbb with hex digits only. A length check alone
    /// would let "#gggggg" through, and the browser then silently drops it.</summary>
    private static readonly System.Text.RegularExpressions.Regex HexColor =
        new("^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private bool CustomFieldsAreStale() =>
        _settings.CustomFieldsFetchedAtUtc is not { } fetchedAt || DateTime.UtcNow - fetchedAt > TimeSpan.FromHours(24);

    /// <summary>Fetches this host's custom fields and stores them as optional columns.
    /// Kept separate from the colour palette so a metadata failure here leaves the
    /// previously discovered fields intact.</summary>
    private async Task SeedCustomFieldsAsync()
    {
        var caller = _caller;
        if (caller is null) return;

        try
        {
            var fields = await caller.GetFieldsAsync();
            if (fields.Count == 0) return;

            lock (_lock)
            {
                _settings.CustomFields = fields
                    .Select(f => new CustomField { Id = f.Id, Name = f.Name, Type = f.Type })
                    .ToList();
                _settings.CustomFieldsFetchedAtUtc = DateTime.UtcNow;
            }

            SaveSettingsLocked();
        }
        catch
        {
            // Best effort; the previously cached catalog stays in place.
        }
    }

    /// <summary>Fetches an avatar through the authenticated caller. The browser cannot
    /// supply our Jira credentials, so images are proxied server-side.</summary>
    public async Task<(byte[] Bytes, string ContentType)> GetAvatarAsync(string url)
    {
        var caller = _caller;
        if (caller is null || string.IsNullOrWhiteSpace(url)) return (Array.Empty<byte>(), string.Empty);

        // Only allow URLs on the connected host, so this cannot be used as an
        // open proxy for arbitrary addresses.
        if (!Uri.TryCreate(caller.BaseUrl, UriKind.Absolute, out var baseUri) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var target) ||
            target.Scheme != baseUri.Scheme ||
            !target.Host.Equals(baseUri.Host, StringComparison.OrdinalIgnoreCase) ||
            target.Port != baseUri.Port)
            return (Array.Empty<byte>(), string.Empty);

        return await caller.GetBinaryAsync(url);
    }

    /// <summary>Sets one colour. <paramref name="kind"/> is "status" or "priority".</summary>
    public bool SetColor(string kind, string name, string color)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(color)) return false;
        if (!HexColor.IsMatch(color)) return false;

        // An unknown kind must not silently fall through to the status map.
        bool isPriority;
        if (string.Equals(kind, "priority", StringComparison.OrdinalIgnoreCase)) isPriority = true;
        else if (string.Equals(kind, "status", StringComparison.OrdinalIgnoreCase)) isPriority = false;
        else return false;

        lock (_lock)
        {
            // An older settings file may carry an explicit null map.
            if (isPriority)
            {
                _settings.PriorityColors ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                _settings.PriorityColors[name] = color;
            }
            else
            {
                _settings.StatusColors ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                _settings.StatusColors[name] = color;
            }
        }

        SaveSettingsLocked();
        return true;
    }

    public void Logout()
    {
        _caller = null;
        lock (_lock)
        {
            _refreshError = null;
            _refreshErrorKind = null;
            _tasks.Clear();
            _detachedRunning.Clear();
        }
        StopAllTimers();
    }

    // --- Queries ---

    public string JqlSearch
    {
        get => _jqlSearch;
        set
        {
            lock (_lock)
            {
                _jqlSearch = value ?? string.Empty;
                _settings.JqlSearch = _jqlSearch;

                // Typing a query by hand drops the saved-query association, so a
                // restart restores what was actually shown, not a stale name.
                if (!_settings.SavedQueries.Any(q => q.Jql == _jqlSearch))
                    _settings.SavedQueryName = null;
            }

            SaveSettingsLocked();
        }
    }

    /// <summary>The saved query currently selected in the UI, if any.</summary>
    public string? SavedQueryName
    {
        get => _settings.SavedQueryName;
        set
        {
            lock (_lock) _settings.SavedQueryName = string.IsNullOrWhiteSpace(value) ? null : value;
            SaveSettingsLocked();
        }
    }

    /// <summary>Built-in fields plus only those custom fields the user has enabled.
    /// Asking for every custom field makes the search slow and, on some instances,
    /// rejected outright, so hidden ones are omitted.</summary>
    private string[] BuildFieldList()
    {
        var fields = new List<string>
        {
            "status", "assignee", "summary", "creator", "created", "priority", "reporter",
            "timespent", "worklog",
            // Added for the extra columns; Jira omits fields not listed here.
            "issuetype", "project", "updated", "duedate", "resolution", "resolutiondate",
            "labels", "components", "versions", "fixVersions", "timeoriginalestimate",
            "timeestimate", "attachment", "comment", "watches", "votes", "progress",
            "lastViewed", "subtasks", "issuelinks",
            // People pickers offered as first-class columns.
            ReviewerFieldId, DeveloperFieldId
        };

        foreach (var cf in _settings.CustomFields ?? new List<CustomField>())
        {
            if (string.IsNullOrWhiteSpace(cf.Id)) continue;
            if (_hiddenColumns.Contains(cf.Id)) continue;
            fields.Add(cf.Id);
        }

        return fields.ToArray();
    }

    /// <summary>Runs the current JQL (or <paramref name="jqlOverride"/> without saving it)
    /// and merges the rows. Returns the error text on failure, null on success. A rejected
    /// query leaves the existing rows alone and records the error in the state, so the UI
    /// can say the rows belong to the previous query instead of silently showing them.</summary>
    public const string BusyMessage = "A refresh is already running. Try again in a moment.";

    public async Task<string?> RefreshAsync(string? jqlOverride = null, bool waitForRunning = false)
    {
        var caller = _caller;
        if (caller is null) return null;

        // A refresh that follows a write (worklog, column change) must not be skipped, or the
        // screen keeps pre-write data: wait for the running one to finish, then run.
        if (waitForRunning) await _refreshGate.WaitAsync();
        // Overlapping refreshes would reconcile twice from two snapshots and churn the grid.
        else if (!_refreshGate.Wait(0)) return jqlOverride is null ? null : BusyMessage;

        string jql;
        string[] fields;
        _rejectingTypedQuery = jqlOverride is not null;
        lock (_lock)
        {
            _lastRefreshTryUtc = DateTime.UtcNow;
            jql = jqlOverride ?? _jqlSearch;
            fields = BuildFieldList();
        }

        try
        {
            // Page through every match: Jira returns at most MaxResults per call, and Total says how many exist.
            var issues = new List<JiraIssue>();
            SearchResponse s;
            do
            {
                s = await caller.Call(a => a.Search, new SearchRequest
                {
                    Jql = jql,
                    Fields = fields,
                    MaxResults = MaxResults,
                    StartAt = issues.Count
                });
                if (!s.IsOk || s.Issues is null) break;
                issues.AddRange(s.Issues);
            } while (s.Issues.Length > 0 && issues.Count < s.Total);

            if (!s.IsOk || s.Issues is null)
            {
                if (caller.AuthRejected)
                    return SetRefreshError("auth", "Jira rejected the saved credentials (password changed or token revoked). Log in again to reconnect.");
                if (s.HttpStatusCode == System.Net.HttpStatusCode.BadRequest)
                    return SetRefreshError("jql", s.ErrorText());
                return SetRefreshError("network", $"Jira search failed: {s.ErrorText()}");
            }

            s.Issues = issues.ToArray();
            await EnrichWorklogsAsync(s.Issues);
            Merge(s.Issues);
            lock (_lock) _lastRefreshOkUtc = DateTime.UtcNow;
            return SetRefreshError(null, null);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            return SetRefreshError("network", $"Could not reach Jira: {ex.Message}");
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private string? SetRefreshError(string? kind, string? message)
    {
        // A rejected typed query is reported to the caller only; the state keeps describing the saved one.
        if (message is not null && _rejectingTypedQuery) return message;
        lock (_lock)
        {
            _refreshErrorKind = kind;
            _refreshError = message;
        }
        return message;
    }

    /// <summary>Runs a typed query and adopts it only if Jira accepts it. Decision: a
    /// rejected query is NOT saved as the current query (the previous one stays, so a
    /// restart never loads a query that cannot run). Returns the rejection text, or null.</summary>
    public async Task<string?> SetJqlAsync(string jql, string? savedQueryName)
    {
        var error = await RefreshAsync(jql);
        if (error is not null) return error;

        JqlSearch = jql;
        SavedQueryName = savedQueryName;
        return null;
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

        // Issues are independent; a small gate keeps the Jira load bounded.
        using var gate = new SemaphoreSlim(4);
        var tasks = issues.Select(async issue =>
        {
            var worklog = issue.Fields.Worklog;
            if (worklog is null || string.IsNullOrEmpty(issue.Key)) return;

            // The embedded page already covers every entry - nothing to fetch.
            if (worklog.Worklogs is not null && worklog.Worklogs.Length >= worklog.Total) return;

            // A failed or short page means the list is partial: keep the embedded page rather than undercount.
            (List<JiraWorklog> Worklogs, bool Complete) fetched;
            await gate.WaitAsync();
            try
            {
                fetched = await caller.GetWorklogsStartedAfterAsync(issue.Key, since);
            }
            finally
            {
                gate.Release();
            }

            var (recent, complete) = fetched;
            if (!complete || recent.Count == 0) return;

            worklog.Worklogs = recent.ToArray();
            worklog.Total = recent.Count;
            worklog.MaxResults = recent.Count;
        });
        await Task.WhenAll(tasks);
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

            // Anything past the incoming count is no longer returned. A dropped task
            // that is still timing keeps running and moves to _detachedRunning, so a
            // filter change cannot silently end the user's work session. Anything
            // else -- including a detached task that reappears in the results -- is
            // simply forgotten.
            while (_tasks.Count > issues.Length)
            {
                var dropped = _tasks[^1];
                _tasks.RemoveAt(_tasks.Count - 1);

                if (_timeEntries.TryGetValue(dropped.Id, out var entry) && entry.IsRunning)
                {
                    FlushEntry(entry);
                    dropped.Timed = TimeSpan.FromSeconds(entry.ElapsedSeconds);
                    _detachedRunning[dropped.Id] = dropped;
                    // Persist now: a filter change must not leave accrued time at
                    // risk for up to the 60-tick save interval.
                    PersistNow();
                }
            }

            // A task that came back into the results no longer needs its pinned copy.
            foreach (var t in _tasks)
            {
                if (!string.IsNullOrEmpty(t.Id)) _detachedRunning.Remove(t.Id);

                // Keep the pinned snapshot fresh with whatever the results say.
                if (!string.IsNullOrEmpty(t.Id) && _pinnedTaskIds.Contains(t.Id))
                {
                    _pinnedTasks[t.Id] = t;
                    SavePinnedLocked();
                }
            }
        }
    }

    /// <summary>Picks one avatar URL from Jira's size map, preferring 32px and
    /// falling back through the other sizes. Returns null when there is none.</summary>
    private static string? PickAvatar(Dictionary<string, string>? urls)
    {
        if (urls is null || urls.Count == 0) return null;
        foreach (var size in new[] { "32x32", "48x48", "24x24", "16x16" })
        {
            if (urls.TryGetValue(size, out var url) && !string.IsNullOrWhiteSpace(url)) return url;
        }
        return urls.Values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
    }

    /// <summary>Flattens a custom field's JSON value to display text. User pickers
    /// carry displayName, arrays carry items, everything else falls back to the raw
    /// scalar so an unanticipated shape still shows something useful.</summary>
    private static string CustomValueText(System.Text.Json.JsonElement el, string type)
    {
        try
        {
            switch (el.ValueKind)
            {
                case System.Text.Json.JsonValueKind.Null:
                case System.Text.Json.JsonValueKind.Undefined:
                    return string.Empty;

                case System.Text.Json.JsonValueKind.String:
                    return el.GetString() ?? string.Empty;

                case System.Text.Json.JsonValueKind.Number:
                    return el.ToString();

                case System.Text.Json.JsonValueKind.True:
                    return "Yes";
                case System.Text.Json.JsonValueKind.False:
                    return "No";

                case System.Text.Json.JsonValueKind.Array:
                {
                    var parts = el.EnumerateArray()
                        .Select(item => CustomValueText(item, type))
                        .Where(s => !string.IsNullOrWhiteSpace(s));

                    // A user picker joins with "; " so a display name containing a
                    // comma ("Smith, John") is not mistaken for two people by the
                    // UI's single-vs-multi detection.
                    var sep = type == "userarray" ? "; " : ", ";
                    return string.Join(sep, parts);
                }

                case System.Text.Json.JsonValueKind.Object:
                    // User, priority, version and similar objects all carry a name or
                    // displayName; prefer the human-readable one.
                    if (el.TryGetProperty("displayName", out var dn)) return dn.GetString() ?? string.Empty;
                    if (el.TryGetProperty("name", out var n)) return n.GetString() ?? string.Empty;
                    if (el.TryGetProperty("value", out var v)) return v.GetString() ?? string.Empty;
                    return string.Empty;

                default:
                    return string.Empty;
            }
        }
        catch
        {
            return string.Empty;
        }
    }

    private void Apply(DisplayTask task, JiraIssue issue)
    {
        task.Id = issue.Id;
        task.Key = issue.Key;
        task.IssuePageUrl = $"{_caller?.BaseUrl}/browse/{issue.Key}";
        task.Status = issue.Fields.Status?.Name;
        task.Summary = issue.Fields.Summary;
        task.Assignee = issue.Fields.Assignee?.DisplayName;
        task.AssigneeAvatar = PickAvatar(issue.Fields.Assignee?.AvatarUrls);
        task.Created = issue.Fields.Created;
        task.Creator = issue.Fields.Creator?.DisplayName;
        task.CreatorAvatar = PickAvatar(issue.Fields.Creator?.AvatarUrls);
        task.Priority = issue.Fields.Priority?.Name;
        task.Reporter = issue.Fields.Reporter?.DisplayName;
        task.ReporterAvatar = PickAvatar(issue.Fields.Reporter?.AvatarUrls);
        task.LoggedInJira = TimeSpan.FromSeconds(issue.Fields.Timespent ?? 0);
        task.LoggedTodayByMe = ComputeLoggedTodayByMe(issue);

        // Fields added for the optional extra columns. Jira only returns what the
        // search request asked for; anything absent stays at its default.
        var f = issue.Fields;
        task.IssueType = f.Issuetype?.Name;
        task.Project = f.Project is null ? null : $"{f.Project.Key} - {f.Project.Name}";
        task.Updated = f.Updated;
        task.DueDate = f.Duedate;
        task.Resolution = f.Resolution?.Name;
        task.ResolutionDate = f.Resolutiondate;
        task.Labels = f.Labels is { Length: > 0 } ? string.Join(", ", f.Labels) : null;
        task.Components = f.Components is { Length: > 0 }
            ? string.Join(", ", f.Components.Select(c => c.Name))
            : null;
        task.Versions = f.Versions is { Length: > 0 }
            ? string.Join(", ", f.Versions.Select(v => v.Name))
            : null;
        task.FixVersions = f.FixVersions is { Length: > 0 }
            ? string.Join(", ", f.FixVersions.Select(v => v.Name))
            : null;
        task.OriginalEstimate = f.Timeoriginalestimate is int oe ? TimeSpan.FromSeconds(oe) : null;
        task.RemainingEstimate = f.Timeestimate is int re ? TimeSpan.FromSeconds(re) : null;
        task.AttachmentCount = f.Attachment?.Length ?? 0;
        task.CommentCount = f.Comment?.Total ?? 0;
        task.WatchCount = f.Watches?.WatchCount ?? 0;
        task.VoteCount = f.Votes?.Votes ?? 0;
        task.ProgressPercent = f.Progress?.Percent ?? 0;
        task.LastViewed = f.LastViewed;
        task.SubtaskCount = f.Subtasks?.Length ?? 0;
        task.IssueLinkCount = f.Issuelinks?.Length ?? 0;

        // Custom fields: the extension-data bag holds everything the POCO does not
        // name, keyed by the field id Jira uses in the request.
        task.CustomValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (f.ExtraFields is { Count: > 0 })
        {
            foreach (var cf in _settings.CustomFields ?? new List<CustomField>())
            {
                if (!f.ExtraFields.TryGetValue(cf.Id, out var el)) continue;
                var text = CustomValueText(el, cf.Type);
                if (!string.IsNullOrEmpty(text)) task.CustomValues[cf.Id] = text;
            }
        }

        // Reviewer and Developer are declared on the POCO, so they bind to typed
        // properties rather than the extension bag. Read them directly, including
        // the avatar so these columns can render one like Assignee does.
        if (!string.IsNullOrWhiteSpace(f.Customfield_11201?.DisplayName))
        {
            task.CustomValues["Reviewer"] = f.Customfield_11201!.DisplayName;
            var avatar = PickAvatar(f.Customfield_11201.AvatarUrls);
            if (avatar is not null) task.CustomAvatars["Reviewer"] = avatar;
        }
        if (!string.IsNullOrWhiteSpace(f.Customfield_10804?.DisplayName))
        {
            task.CustomValues["Developer"] = f.Customfield_10804!.DisplayName;
            var avatar = PickAvatar(f.Customfield_10804.AvatarUrls);
            if (avatar is not null) task.CustomAvatars["Developer"] = avatar;
        }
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
                // The first start since the last worklog is when the unlogged work began.
                // Unlogged time of under a minute (or logged elsewhere in Jira) no longer
                // belongs to the old start, so a stale start is replaced.
                var started = _tasks.FirstOrDefault(t => t.Id == taskId);
                if (started is not null && started.Timed - started.LoggedTodayByMe < TimeSpan.FromMinutes(1))
                    entry.PendingSinceUtc = null;
                entry.PendingSinceUtc ??= DateTime.UtcNow;
                entry.IsRunning = true;
                entry.RunningSinceUtc = DateTime.UtcNow;
            }

            var task = _tasks.FirstOrDefault(t => t.Id == taskId);
            if (task is not null) task.IsTimerRunning = entry.IsRunning;
        }

        PersistNow();
    }

    /// <summary>Overwrites today's tracked total for a task, e.g. after the user
    /// forgot to start the timer but knows how long they worked. A running timer
    /// keeps running; only its accumulated total is corrected, so elapsed time
    /// since it was started is not lost.</summary>
    public bool CorrectTime(string taskId, int seconds)
    {
        if (string.IsNullOrWhiteSpace(taskId) || seconds < 0) return false;

        lock (_lock)
        {
            var entry = GetOrCreateEntry(taskId);
            entry.ElapsedSeconds = seconds;
            // A running timer restarts its segment from now, so the corrected total
            // is not double-counted by the time already spent running.
            if (entry.IsRunning) entry.RunningSinceUtc = DateTime.UtcNow;
            // The old start no longer describes the corrected total.
            entry.PendingSinceUtc = entry.IsRunning ? DateTime.UtcNow : null;

            var task = _tasks.FirstOrDefault(t => t.Id == taskId);
            if (task is not null) task.Timed = TimeSpan.FromSeconds(seconds);
        }

        PersistNow();
        return true;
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
    public async Task<(bool Ok, string Message)> LogTimeAsync(string taskId, string description, int? requestedMinutes = null)
    {
        var caller = _caller;
        if (caller is null) return (false, "Not logged in.");

        DisplayTask? task;
        TimeSpan pending;

        lock (_lock)
        {
            task = _tasks.FirstOrDefault(t => t.Id == taskId);
            if (task is null) return (false, "Task not found.");
            // A second click while a post is in flight would log the same pending time twice.
            if (!_loggingTaskIds.Add(taskId)) return (false, "A worklog is already being posted for this task.");

            // Bring Timed up to the current second first.
            FlushRunning(task);
            pending = task.Timed - task.LoggedTodayByMe;
        }

        // Jira records time in whole minutes; anything below a minute is not
        // representable there, so drop the remainder instead of posting it.
        var minutes = (int)Math.Floor(pending.TotalMinutes);
        if (minutes <= 0)
        {
            lock (_lock) _loggingTaskIds.Remove(taskId);
            return (false, "Less than a minute of unlogged time - nothing to log yet.");
        }

        // The server stays the authority: a caller may log fewer whole minutes, never more
        // than the pending time and never zero.
        if (requestedMinutes is int rm)
        {
            if (rm < 1 || rm > minutes)
            {
                lock (_lock) _loggingTaskIds.Remove(taskId);
                return (false, $"Minutes must be between 1 and {minutes}.");
            }
            minutes = rm;
        }

        DateTime started;
        lock (_lock)
        {
            // Real start of the work; without one (older file) assume it ended now.
            started = _timeEntries.TryGetValue(taskId, out var pe) && pe.PendingSinceUtc is DateTime ps
                ? ps.ToLocalTime()
                : DateTime.Now.AddMinutes(-minutes);
        }

        try
        {
            var logged = TimeSpan.FromMinutes(minutes);
            var res = await caller.AddWorklogAsync(task.Key, minutes * 60, description ?? string.Empty, started);

            if (!res.IsOk)
                return (false, $"Jira rejected the worklog ({res.HttpStatusCode}).");

            lock (_lock)
            {
                _settings.LastWorklogDescriptions[task.Key] = description ?? string.Empty;
                if (_timeEntries.TryGetValue(taskId, out var le))
                {
                    // What is left (under a minute, or minutes not logged) starts after what was posted.
                    var left = pending - logged;
                    le.PendingSinceUtc = left >= TimeSpan.FromMinutes(1) && le.PendingSinceUtc is DateTime ps2
                        ? ps2 + logged
                        : (le.IsRunning ? DateTime.UtcNow : null);
                }
            }
            PersistNow();

            // Read it back so LoggedTodayByMe (and therefore the pending amount) reflects reality.
            await RefreshAsync(null, waitForRunning: true);
            return (true, $"Logged {DurationFormat.Format(logged)} to {task.Key}.");
        }
        finally
        {
            lock (_lock) _loggingTaskIds.Remove(taskId);
        }
    }

    private void OnTick()
    {
        // Runs on a timer thread: an unhandled exception here would take the process down.
        try { OnTickCore(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Jira tick failed: " + ex.Message); }
    }

    private void OnTickCore()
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

            // Detached running tasks keep ticking too, and any whose timer has
            // stopped (or whose day rolled over) no longer belongs pinned.
            foreach (var (id, task) in _detachedRunning.ToList())
            {
                if (_timeEntries.TryGetValue(id, out var entry) && entry.IsRunning)
                {
                    anyRunning = true;
                    task.Timed = TimeSpan.FromSeconds(ComputeElapsedSeconds(entry));
                }
                else
                {
                    _detachedRunning.Remove(id);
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

                // Keep the finished day for review instead of discarding it.
                if (entry.ElapsedSeconds >= 1) { entry.PendingSinceUtc = null; _pastEntries.Add(entry); }
                _timeEntries.Remove(taskId);
            }
        }

        PersistNow();
    }

    private static string PastCutoff() => DateTime.Now.Date.AddDays(-PastDaysKept).ToString("yyyy-MM-dd");

    /// <summary>Sets the tracked seconds of a finished day for one task (0 removes it).
    /// Today is corrected with <see cref="CorrectTime"/>; only past days inside the window qualify.</summary>
    public bool CorrectPastTime(string date, string taskId, int seconds)
    {
        if (string.IsNullOrWhiteSpace(taskId) || seconds < 0) return false;

        lock (_lock)
        {
            if (string.CompareOrdinal(date, TodayKey()) >= 0 || string.CompareOrdinal(date, PastCutoff()) < 0) return false;
            var entry = _pastEntries.FirstOrDefault(e => e.Date == date && e.TaskId == taskId);
            if (entry is null) return false;
            if (seconds == 0) _pastEntries.Remove(entry);
            else entry.ElapsedSeconds = seconds;
        }

        PersistNow();
        return true;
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

        SaveSettingsLocked();
    }

    public void DeleteQuery(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;

        lock (_lock)
        {
            _settings.SavedQueries.RemoveAll(q => q.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

            // The deleted query can no longer be selected on the next start.
            if (string.Equals(_settings.SavedQueryName, name, StringComparison.OrdinalIgnoreCase))
                _settings.SavedQueryName = null;
        }

        SaveSettingsLocked();
    }

    // --- Pinned tickets ---

    /// <summary>Tickets shown at the bottom of the grid regardless of where the
    /// JQL would sort them, in the order the user pinned them.</summary>
    public IReadOnlyList<string> PinnedTaskIds
    {
        get { lock (_lock) return _pinnedTaskIds.ToArray(); }
    }

    /// <summary>Pins a ticket to the bottom, or unpins it. Returns false when the
    /// id is empty. Pinning twice is a no-op, so the order stays as first pinned.</summary>
    public bool SetPinned(string taskId, bool pinned)
    {
        if (string.IsNullOrWhiteSpace(taskId)) return false;

        lock (_lock)
        {
            var index = _pinnedTaskIds.IndexOf(taskId);
            if (pinned && index < 0) _pinnedTaskIds.Add(taskId);
            else if (!pinned && index >= 0) _pinnedTaskIds.RemoveAt(index);
            else return true;

            // Seed or drop the snapshot, so a ticket that later drops out of the
            // results still has something to draw at the bottom.
            if (pinned)
            {
                var task = _tasks.FirstOrDefault(t => t.Id == taskId)
                    ?? (_detachedRunning.TryGetValue(taskId, out var detached) ? detached : null);
                if (task is not null) _pinnedTasks[taskId] = task;
            }
            else _pinnedTasks.Remove(taskId);

            SavePinnedLocked();
        }

        SaveSettingsLocked();
        return true;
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

        SaveSettingsLocked();
    }

    /// <summary>Bulk column visibility. "all" shows every built-in column but leaves custom
    /// fields as they are (BuildFieldList warns that requesting them all makes search slow);
    /// "default" restores the first-run set; "compact" keeps only the working essentials.</summary>
    public bool ApplyColumnPreset(string preset)
    {
        var builtIn = ColumnDefs.Select(c => c.Key).ToList();
        lock (_lock)
        {
            var custom = (_settings.CustomFields ?? new List<CustomField>()).Select(f => f.Id).ToList();
            switch (preset)
            {
                case "all":
                    foreach (var k in builtIn) _hiddenColumns.Remove(k);
                    break;
                case "default":
                    _hiddenColumns.Clear();
                    foreach (var k in ColumnsAddedInV1) _hiddenColumns.Add(k);
                    foreach (var k in custom) _hiddenColumns.Add(k);
                    break;
                case "compact":
                    var keep = new HashSet<string>(new[] { "Timer", "LogTime", "Key", "Summary", "Status" }, StringComparer.OrdinalIgnoreCase);
                    _hiddenColumns.Clear();
                    foreach (var k in builtIn.Where(k => !keep.Contains(k)).Concat(custom)) _hiddenColumns.Add(k);
                    break;
                default:
                    return false;
            }
            _settings.HiddenTaskColumns = _hiddenColumns.ToArray();
        }

        SaveSettingsLocked();
        return true;
    }

    /// <summary>Records which display variant a cycling column is showing.</summary>
    public void SetColumnView(string key, int view)
    {
        if (string.IsNullOrWhiteSpace(key)) return;

        lock (_lock)
        {
            _columnViews[key] = view;
            _settings.ColumnViews = new Dictionary<string, int>(_columnViews, StringComparer.OrdinalIgnoreCase);
        }

        SaveSettingsLocked();
    }

    // --- Persistence & state ---

    /// <summary>Serialises and writes settings while holding the settings lock.
    /// Newtonsoft enumerates the colour dictionaries during serialisation; if the
    /// 1 Hz tick or a request mutated one concurrently, the enumeration would throw
    /// and <see cref="JiraSettingsStore.Save"/> would swallow it, losing the write.
    /// The lock is re-entrant, so callers that already hold it are unaffected.</summary>
    private void SaveSettingsLocked()
    {
        lock (_lock) _store.Save(_settings);
    }

    /// <summary>Writes the pinned ids and their rows into the settings. Call under the lock.
    /// The rows are what makes a pin survive a restart and a query that no longer matches.</summary>
    private void SavePinnedLocked()
    {
        _settings.PinnedTaskIds = _pinnedTaskIds.ToList();
        _settings.PinnedTasks = _pinnedTaskIds
            .Where(id => _pinnedTasks.TryGetValue(id, out var t))
            .Select(id => new PinnedTask { Id = id, Key = _pinnedTasks[id].Key, Summary = _pinnedTasks[id].Summary })
            .ToList();
    }

    private void PersistNow()
    {
        lock (_lock)
        {
            var today = TodayKey();
            // Remember which issue each entry is for, so past days stay readable.
            foreach (var e in _timeEntries.Values)
            {
                var t = _tasks.FirstOrDefault(x => x.Id == e.TaskId)
                    ?? (_pinnedTasks.TryGetValue(e.TaskId, out var pt) ? pt : null)
                    ?? (_detachedRunning.TryGetValue(e.TaskId, out var dt) ? dt : null);
                if (t is not null) { e.Key = t.Key; e.Summary = t.Summary; }
            }
            _pastEntries.RemoveAll(e => string.CompareOrdinal(e.Date, PastCutoff()) < 0);
            _settings.TaskTimeEntries = _timeEntries.Values.Where(e => e.Date == today).Concat(_pastEntries).ToList();
        }

        SaveSettingsLocked();
    }

    private static string TodayKey() => DateTime.Now.ToString("yyyy-MM-dd");

    /// <summary>Builds the full snapshot the web UI renders.</summary>
    /// <summary>The chip colours the user chose, by the name of a status or a priority.</summary>
    public (Dictionary<string, string> Status, Dictionary<string, string> Priority) ChipColors()
    {
        lock (_lock)
        {
            return (new(_settings.StatusColors ?? new(), StringComparer.OrdinalIgnoreCase), new(_settings.PriorityColors ?? new(), StringComparer.OrdinalIgnoreCase));
        }
    }

    public object GetState()
    {
        lock (_lock)
        {
            object Project(DisplayTask t)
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
                    assigneeAvatar = t.AssigneeAvatar,
                    created = t.Created,
                    // createdAgo is derived client-side: it changes every second and
                    // would otherwise make this payload differ on every poll.
                    creator = t.Creator,
                    creatorAvatar = t.CreatorAvatar,
                    priority = t.Priority,
                    reporter = t.Reporter,
                    reporterAvatar = t.ReporterAvatar,
                    issueType = t.IssueType,
                    project = t.Project,
                    updated = t.Updated,
                    dueDate = t.DueDate,
                    resolution = t.Resolution,
                    resolutionDate = t.ResolutionDate,
                    labels = t.Labels,
                    components = t.Components,
                    versions = t.Versions,
                    fixVersions = t.FixVersions,
                    originalEstimate = t.OriginalEstimate is null ? null : DurationFormat.Format(t.OriginalEstimate.Value),
                    remainingEstimate = t.RemainingEstimate is null ? null : DurationFormat.Format(t.RemainingEstimate.Value),
                    attachmentCount = t.AttachmentCount,
                    commentCount = t.CommentCount,
                    watchCount = t.WatchCount,
                    voteCount = t.VoteCount,
                    progressPercent = t.ProgressPercent,
                    lastViewed = t.LastViewed,
                    subtaskCount = t.SubtaskCount,
                    issueLinkCount = t.IssueLinkCount,
                    customValues = new Dictionary<string, string>(t.CustomValues, StringComparer.OrdinalIgnoreCase),
                    customAvatars = new Dictionary<string, string>(t.CustomAvatars, StringComparer.OrdinalIgnoreCase),
                    isTimerRunning = t.IsTimerRunning,
                    timedSeconds = (long)t.Timed.TotalSeconds,
                    timedLabel = DurationFormat.Format(t.Timed),
                    loggedTodayByMeSeconds = (long)t.LoggedTodayByMe.TotalSeconds,
                    loggedInJiraSeconds = (long)t.LoggedInJira.TotalSeconds,
                    jiraLoggedSummary = $"{DurationFormat.Format(t.LoggedTodayByMe)} / {DurationFormat.Format(t.LoggedInJira)}",
                    pendingSeconds = (long)pendingClamped.TotalSeconds,
                    pendingSinceUtc = _timeEntries.TryGetValue(t.Id, out var pse) ? pse.PendingSinceUtc : null,
                    lastDescription = _settings.LastWorklogDescriptions.TryGetValue(t.Key, out var ld) ? ld : null,
                    logButtonLabel = DurationFormat.Format(pendingClamped),
                    canLogTime = pendingClamped >= TimeSpan.FromMinutes(1)
                };
            }

            var tasks = _tasks.Select(Project).ToList();

            // Pinned tickets, in pin order, independent of the current results:
            // prefer the live row (so it keeps ticking) and fall back to the
            // snapshot kept for tickets the JQL no longer returns.
            var pinnedTasks = _pinnedTaskIds
                .Select(id => _tasks.FirstOrDefault(t => t.Id == id)
                    ?? (_pinnedTasks.TryGetValue(id, out var snap) ? snap : null))
                .Where(t => t is not null)
                .Select(t => Project(t!))
                .ToList();

            // Running timers whose task fell out of the current results. Sent
            // separately so the UI can pin them at the bottom of the page.
            var detachedRunning = _detachedRunning.Values
                .Where(t => _timeEntries.TryGetValue(t.Id, out var e) && e.IsRunning)
                .Select(t =>
                {
                    if (_timeEntries.TryGetValue(t.Id, out var e))
                        t.Timed = TimeSpan.FromSeconds(ComputeElapsedSeconds(e));
                    return Project(t);
                })
                .ToList();

            // Built-in columns first, then the instance's custom fields. Both use the
            // same key/header/visible shape so the UI treats them identically.
            var columns = ColumnDefs.Select(c => new
            {
                key = c.Key,
                header = c.Header,
                visible = !_hiddenColumns.Contains(c.Key),
                custom = false,
                // The two people pickers render like Assignee, so they get the
                // user type and its name-format cycling.
                type = (string?)(c.Key == "Reviewer" || c.Key == "Developer" ? "user" : null)
            })
            .Concat((_settings.CustomFields ?? new List<CustomField>()).Select(f => new
            {
                key = f.Id,
                header = f.Name,
                visible = !_hiddenColumns.Contains(f.Id),
                custom = true,
                type = (string?)f.Type
            }))
            .ToList();

            var totalElapsed = TimeSpan.FromSeconds(_timeEntries.Values.Sum(ComputeElapsedSeconds));
            var totalLogged = TimeSpan.FromSeconds(_tasks.Sum(t => t.LoggedTodayByMe.TotalSeconds));

            return new
            {
                loggedIn = IsLoggedIn,
                // A lost session shows the login form; this says why.
                sessionLost = _caller?.AuthRejected ?? false,
                refreshedAtUtc = _lastRefreshOkUtc,
                refreshTriedAtUtc = _lastRefreshTryUtc,
                pastDays = _pastEntries.GroupBy(e => e.Date).OrderByDescending(g => g.Key).Select(g => new
                {
                    date = g.Key,
                    totalSeconds = (long)g.Sum(e => e.ElapsedSeconds),
                    entries = g.Select(e => new { taskId = e.TaskId, key = e.Key ?? e.TaskId, summary = e.Summary, seconds = (long)e.ElapsedSeconds }).ToList()
                }).ToList(),
                refreshError = _refreshError,
                refreshErrorKind = _refreshErrorKind,
                jiraUser = _caller?.Myself?.DisplayName,
                host = _settings.Host,
                username = _settings.Username,
                hasSavedPassword = !string.IsNullOrEmpty(_settings.EncryptedPassword),
                jqlSearch = _jqlSearch,
                savedQueryName = _settings.SavedQueryName,
                tasks,
                detachedRunning,
                pinnedTasks,
                pinnedTaskIds = _pinnedTaskIds.ToList(),
                columns,
                columnViews = new Dictionary<string, int>(_columnViews, StringComparer.OrdinalIgnoreCase),
                statusColors = new Dictionary<string, string>(_settings.StatusColors ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase),
                priorityColors = new Dictionary<string, string>(_settings.PriorityColors ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase),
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
        public string? AssigneeAvatar;
        public DateTime? Created;
        public string? Creator;
        public string? CreatorAvatar;
        public string? Priority;
        public string? Reporter;
        public string? ReporterAvatar;
        public string? IssueType;
        public string? Project;
        public DateTime? Updated;
        public DateTime? DueDate;
        public string? Resolution;
        public DateTime? ResolutionDate;
        public string? Labels;
        public string? Components;
        public string? Versions;
        public string? FixVersions;
        public TimeSpan? OriginalEstimate;
        public TimeSpan? RemainingEstimate;
        public int AttachmentCount;
        public int CommentCount;
        public int WatchCount;
        public int VoteCount;
        public int ProgressPercent;
        public DateTime? LastViewed;
        public int SubtaskCount;
        public int IssueLinkCount;
        public Dictionary<string, string> CustomValues = new(StringComparer.OrdinalIgnoreCase);
        // Avatar URL per custom people picker, keyed by column key (Reviewer/Developer).
        public Dictionary<string, string> CustomAvatars = new(StringComparer.OrdinalIgnoreCase);
        public TimeSpan Timed;
        public TimeSpan LoggedInJira;
        public TimeSpan LoggedTodayByMe;
        public bool IsTimerRunning;
    }
}
