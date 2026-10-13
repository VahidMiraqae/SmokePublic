using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows.Threading;

namespace GitMyWay.ViewModels;

/// <summary>
/// Per-task daily time tracking. <see cref="DisplayTaskVm"/> only holds display state
/// (Timed/IsTimerRunning) and forwards user actions here; this class owns the authoritative
/// per-task entries, the once-a-second tick, and persistence. What's "logged" is read from real
/// Jira data in <see cref="TaskMainVm.Commands"/>'s Apply(), not tracked here -- this file only
/// ever concerns itself with the app's own local daily stopwatch (Timed).
/// </summary>
public partial class TaskMainVm
{
    private readonly Dictionary<string, TaskTimeEntry> _timeEntries = new();
    private DispatcherTimer? _tickTimer;
    private int _ticksSinceSave;

    /// <summary>The day every entry in <see cref="_timeEntries"/> belongs to. Compared against
    /// <see cref="TodayKey"/> on every tick so a timer left running across midnight gets force-
    /// stopped instead of silently ticking into a new day.</summary>
    private string _currentDay = "";

    /// <summary>Sum across every tracked task today, including ones not currently in the grid.</summary>
    [ObservableProperty]
    public partial TimeSpan TodayTotalElapsed { get; set; }

    /// <summary>
    /// Sum of <see cref="DisplayTaskVm.LoggedTodayByMe"/> across every task currently in the
    /// grid. Unlike <see cref="TodayTotalElapsed"/> this can only cover what's visible right now
    /// -- it's real Jira data re-fetched on every refresh, not something this app persists for
    /// tasks that have scrolled out of the current JQL results.
    /// </summary>
    [ObservableProperty]
    public partial TimeSpan TodayTotalLogged { get; set; }

    private void InitializeTimers()
    {
        _currentDay = TodayKey();
        foreach (var entry in mainVm.Configs.TaskTimeEntries)
        {
            if (entry.Date != _currentDay) continue;

            // IsRunning/RunningSinceUtc are trusted across a restart -- a timer left running when
            // the app last closed keeps counting the wall-clock time it was closed, same as a
            // stopwatch left running. OnTick recomputes elapsed from RunningSinceUtc regardless
            // of how long ago that was, so no special resume step is needed here.
            _timeEntries[entry.TaskId] = entry;
        }

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tickTimer.Tick += OnTick;
        _tickTimer.Start();

        RecomputeTodayTotal();
    }

    /// <summary>Stops the shared tick loop. Called on logout so a discarded TaskMainVm doesn't
    /// keep ticking (and periodically saving) in the background forever.</summary>
    internal void StopTicking()
    {
        if (_tickTimer is null) return;
        _tickTimer.Stop();
        _tickTimer.Tick -= OnTick;
        _tickTimer = null;
    }

    /// <summary>
    /// Restores whatever's tracked for this task so far today. Called when a task is first seen
    /// this session (Merge()'s "new row" branch) -- covers both an app restart and a task that
    /// briefly dropped out of the JQL results and came back.
    /// </summary>
    internal void ApplyPersistedState(DisplayTaskVm task)
    {
        task.Owner = this;
        if (_timeEntries.TryGetValue(task.Id, out var entry))
        {
            task.Timed = TimeSpan.FromSeconds(ComputeElapsedSeconds(entry));
            task.IsTimerRunning = entry.IsRunning;
        }
    }

    internal void ToggleTimer(DisplayTaskVm task)
    {
        var entry = GetOrCreateEntry(task.Id);
        if (entry.IsRunning)
        {
            FlushEntry(entry);
            entry.IsRunning = false;
            entry.RunningSinceUtc = null;
        }
        else
        {
            // Only one task's timer may run at a time -- starting this one stops whatever else
            // was running rather than letting both tick simultaneously.
            StopAllRunningExcept(task.Id);
            entry.IsRunning = true;
            entry.RunningSinceUtc = DateTime.UtcNow;
        }
        task.IsTimerRunning = entry.IsRunning;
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

            // Update the visible row too, if the stopped task still has one -- otherwise its
            // button would keep showing "Stop" for a timer that's no longer actually running.
            var otherTask = DisplayTasks.FirstOrDefault(t => t.Id == otherId);
            if (otherTask is not null) otherTask.IsTimerRunning = false;
        }
    }

    /// <summary>Brings Timed up to the current instant without changing whether it's running.</summary>
    internal void FlushRunning(DisplayTaskVm task)
    {
        if (_timeEntries.TryGetValue(task.Id, out var entry))
        {
            FlushEntry(entry);
            task.Timed = TimeSpan.FromSeconds(entry.ElapsedSeconds);
        }
    }

    /// <summary>
    /// Called just before Merge() drops a task's row -- a timer left running for a task no
    /// longer visible would keep ticking with no Stop button left to reach, so stop it here.
    /// </summary>
    internal void StopIfRunningAndFlush(DisplayTaskVm task)
    {
        if (_timeEntries.TryGetValue(task.Id, out var entry) && entry.IsRunning)
        {
            FlushEntry(entry);
            entry.IsRunning = false;
            entry.RunningSinceUtc = null;
            PersistNow();
        }
    }

    /// <summary>What AppConfigurations.Save persists -- always just today's entries.</summary>
    internal TaskTimeEntry[] GetTimeEntriesForSave()
    {
        var today = TodayKey();
        return _timeEntries.Values.Where(e => e.Date == today).ToArray();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var today = TodayKey();
        if (today != _currentDay)
        {
            StopForDayRollover();
            _currentDay = today;
        }

        var anyRunning = false;
        foreach (var task in DisplayTasks)
        {
            if (_timeEntries.TryGetValue(task.Id, out var entry) && entry.IsRunning)
            {
                anyRunning = true;
                task.Timed = TimeSpan.FromSeconds(ComputeElapsedSeconds(entry));
            }
        }
        RecomputeTodayTotal();

        // Rather than writing to disk every second, only persist periodically while something is
        // actually running -- bounds how much a crash could lose without doing a save on every tick.
        if (anyRunning && ++_ticksSinceSave >= 60)
        {
            _ticksSinceSave = 0;
            PersistNow();
        }
    }

    /// <summary>
    /// Fires once, on the first tick after midnight -- force-stops whatever's still running
    /// rather than letting it silently keep ticking into a new day with no visible way to stop
    /// it, then drops every entry (running or not) dated before today. GetTimeEntriesForSave()
    /// would exclude them from the next save anyway; leaving them in <see cref="_timeEntries"/>
    /// would just double-count into TodayTotalElapsed until the next restart.
    /// </summary>
    private void StopForDayRollover()
    {
        foreach (var (taskId, entry) in _timeEntries.ToList())
        {
            if (entry.IsRunning)
            {
                FlushEntry(entry);
                entry.IsRunning = false;
                entry.RunningSinceUtc = null;

                var task = DisplayTasks.FirstOrDefault(t => t.Id == taskId);
                if (task is not null) task.IsTimerRunning = false;
            }

            _timeEntries.Remove(taskId);
        }

        PersistNow();
    }

    private void RecomputeTodayTotal()
    {
        TodayTotalElapsed = TimeSpan.FromSeconds(_timeEntries.Values.Sum(ComputeElapsedSeconds));
    }

    /// <summary>Elapsed seconds for an entry right now -- its flushed total, plus whatever's
    /// accrued since RunningSinceUtc if it's still running.</summary>
    private static double ComputeElapsedSeconds(TaskTimeEntry entry) =>
        entry.ElapsedSeconds + (entry.IsRunning && entry.RunningSinceUtc is DateTime since ? (DateTime.UtcNow - since).TotalSeconds : 0);

    /// <summary>Called after Merge() applies fresh Jira data to every visible task.</summary>
    internal void RecomputeTodayTotalLogged()
    {
        TodayTotalLogged = TimeSpan.FromSeconds(DisplayTasks.Sum(t => t.LoggedTodayByMe.TotalSeconds));
    }

    private TaskTimeEntry GetOrCreateEntry(string taskId)
    {
        if (!_timeEntries.TryGetValue(taskId, out var entry))
        {
            entry = new TaskTimeEntry { TaskId = taskId, Date = TodayKey() };
            _timeEntries[taskId] = entry;
        }
        return entry;
    }

    private static void FlushEntry(TaskTimeEntry entry)
    {
        if (entry.RunningSinceUtc is DateTime since)
        {
            entry.ElapsedSeconds += (DateTime.UtcNow - since).TotalSeconds;
            entry.RunningSinceUtc = DateTime.UtcNow;
        }
    }

    private void PersistNow()
    {
        RecomputeTodayTotal();
        mainVm.SaveConfig();
    }

    private static string TodayKey() => DateTime.Now.ToString("yyyy-MM-dd");
}
