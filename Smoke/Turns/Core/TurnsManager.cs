using System;
using System.Collections.Generic;
using System.Linq;
using Smoke.Services;
using Smoke.Turns.Models;
using Smoke.Turns.Services;

namespace Smoke.Turns.Core;

/// <summary>Input for creating/updating a rotation. Mode is only read on create.</summary>
public class RotationInput
{
    public string Name { get; set; } = string.Empty;
    public string Mode { get; set; } = TurnsEngine.ModeSchedule;
    public List<string> People { get; set; } = new();
    public int FirstIndex { get; set; }
    public DateTime? AnchorDate { get; set; }
    public int IntervalDays { get; set; } = 1;
    public bool SkipWeekends { get; set; }
    public bool CarryOver { get; set; }
    public bool Notify { get; set; }
    public int OverdueAfterDays { get; set; } = 2;
}

/// <summary>Carries a manager validation failure back to the controller as an HTTP status.</summary>
public class TurnsError : Exception
{
    public int Status { get; }
    public string Code { get; }

    public TurnsError(int status, string code, string message) : base(message)
    {
        Status = status;
        Code = code;
    }
}

public class PersonView
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Names of rotations using this person (blocks deletion when non-empty).</summary>
    public List<string> UsedIn { get; set; } = new();
}

public class UpcomingView
{
    public string PersonId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTime? Start { get; set; }
    public DateTime? End { get; set; }
}

public class RotationView
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
    public bool Paused { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>Effective people[] (person ids, in order; duplicates kept).</summary>
    public List<string> People { get; set; } = new();

    /// <summary>A people/order/interval change is staged, applied at the next handoff/slot.</summary>
    public bool HasPending { get; set; }
    public List<string>? PendingPeople { get; set; }
    public PendingSchedule? PendingSchedule { get; set; }

    // configuration (as stored)
    public DateTime? AnchorDate { get; set; }
    public int FirstIndex { get; set; }
    public int IntervalDays { get; set; }
    public bool SkipWeekends { get; set; }
    public bool CarryOver { get; set; }
    public bool Notify { get; set; }
    public int OverdueAfterDays { get; set; }

    // computed
    public string? HolderId { get; set; }
    public int CurrentIndex { get; set; }
    public DateTime? Since { get; set; }
    public DateTime? Until { get; set; }
    public bool NotStarted { get; set; }
    public bool Overdue { get; set; }

    /// <summary>Schedule only: the current slot was marked done.</summary>
    public bool Done { get; set; }
    public List<UpcomingView> NextUp { get; set; } = new();
    public int HistoryCount { get; set; }
}

public class HistoryView
{
    public List<TurnRecord> Records { get; set; } = new();
    public int Total { get; set; }
}

public class TurnsView
{
    public List<PersonView> People { get; set; } = new();
    public List<RotationView> Rotations { get; set; } = new();
}

/// <summary>
/// Owns the turns state (people + rotations), applies the TurnsEngine results,
/// and persists. All public methods are thread-safe; state is computed on
/// request — there are no timers.
/// </summary>
public class TurnsManager
{
    private const int MaxHistory = 500;
    private const int NextUpCount = 3;

    private readonly ITurnsStore _store;
    private readonly object _lock = new();
    private TurnsState _state;

    public TurnsManager() : this(new TurnsStore()) { }

    public TurnsManager(ITurnsStore store)
    {
        _store = store;
        _state = store.Load();
    }

    // ---------------------------------------------------------------- state

    public TurnsView GetView()
    {
        lock (_lock)
        {
            var now = DateTime.Now;
            var changed = false;

            // Apply staged schedule changes whose boundary time has passed.
            foreach (var r in _state.Rotations.Where(r => r.Mode == TurnsEngine.ModeSchedule))
            {
                if (r.PendingSchedule is null || r.PendingApplyAt is null) continue;
                if (now >= r.PendingApplyAt.Value)
                {
                    r.People = r.PendingSchedule.People;
                    r.FirstIndex = r.PendingSchedule.FirstIndex;
                    r.IntervalDays = r.PendingSchedule.IntervalDays;
                    r.SkipWeekends = r.PendingSchedule.SkipWeekends;
                    r.PendingSchedule = null;
                    r.PendingApplyAt = null;
                    changed = true;
                }
            }

            if (changed) _store.Save(_state);
            return BuildView(now);
        }
    }

    public HistoryView GetHistory(string rotationId, int skip, int count)
    {
        if (count is < 1 or > 100) count = 20;
        if (skip < 0) skip = 0;

        lock (_lock)
        {
            var r = Find(rotationId);
            var all = r.History.AsEnumerable().Reverse().ToList();
            return new HistoryView
            {
                Records = all.Skip(skip).Take(count).ToList(),
                Total = all.Count
            };
        }
    }

    // ---------------------------------------------------------------- people

    public TurnsView AddPerson(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            throw new TurnsError(400, "ERR_TURNS_NAME", "A name is required.");
        if (_state.People.Any(p => p.Name.Equals(trimmed, StringComparison.OrdinalIgnoreCase)))
            throw new TurnsError(400, "ERR_TURNS_DUPLICATE", $"“{trimmed}” already exists.");

        lock (_lock)
        {
            _state.People.Add(new Person { Id = NewId(), Name = trimmed });
            _store.Save(_state);
            return BuildView(DateTime.Now);
        }
    }

    public TurnsView DeletePerson(string id)
    {
        lock (_lock)
        {
            var person = _state.People.FirstOrDefault(p => p.Id == id);
            if (person is null)
                throw new TurnsError(404, "ERR_TURNS_NOT_FOUND", "Person not found.");

            var usedIn = _state.Rotations
                .Where(r => r.People.Contains(id)
                    || r.PendingPeople?.Contains(id) == true
                    || r.PendingSchedule?.People.Contains(id) == true)
                .Select(r => r.Name)
                .ToList();
            if (usedIn.Count > 0)
                throw new TurnsError(409, "ERR_TURNS_PERSON_IN_USE",
                    $"“{person.Name}” is used in: {string.Join(", ", usedIn)}.");

            _state.People.Remove(person);

            // Drop the id from staged lists so a later handoff/apply never
            // resurrects a deleted person.
            foreach (var r in _state.Rotations)
            {
                if (r.PendingPeople is { } pp)
                {
                    pp.Remove(id);
                    if (pp.Count == 0) r.PendingPeople = null;
                }
                if (r.PendingSchedule is { } ps)
                {
                    ps.People.Remove(id);
                    if (ps.People.Count == 0)
                    {
                        r.PendingSchedule = null;
                        r.PendingApplyAt = null;
                    }
                }
            }

            _store.Save(_state);
            return BuildView(DateTime.Now);
        }
    }

    // ---------------------------------------------------------------- rotations

    public TurnsView CreateRotation(RotationInput input)
    {
        ValidateInput(input, modeMustBeValid: true);

        lock (_lock)
        {
            var now = DateTime.Now;
            var r = BuildNewRotation(input, now);
            _state.Rotations.Add(r);
            _store.Save(_state);
            return BuildView(now);
        }
    }

    public TurnsView UpdateRotation(string id, RotationInput input)
    {
        ValidateInput(input, modeMustBeValid: false);

        lock (_lock)
        {
            var r = Find(id);
            var now = DateTime.Now;

            // Immediate: identity + behaviour flags.
            r.Name = input.Name.Trim();
            r.Notify = input.Notify;
            r.CarryOver = input.CarryOver;
            r.OverdueAfterDays = Math.Max(0, input.OverdueAfterDays);

            if (r.Mode == TurnsEngine.ModeQueue)
            {
                // People edits stage and apply at the next handoff.
                if (!SameSequence(r.People, input.People))
                    r.PendingPeople = input.People.ToList();
            }
            else
            {
                var scheduleChanged = !SameSequence(r.People, input.People)
                    || input.FirstIndex != r.FirstIndex
                    || input.IntervalDays != r.IntervalDays
                    || input.SkipWeekends != r.SkipWeekends;
                if (scheduleChanged)
                {
                    r.PendingSchedule = new PendingSchedule
                    {
                        People = input.People.ToList(),
                        FirstIndex = input.FirstIndex,
                        IntervalDays = input.IntervalDays,
                        SkipWeekends = input.SkipWeekends
                    };
                    // Applies when the slot that is current at edit time ends.
                    r.PendingApplyAt = TurnsEngine.EvaluateSchedule(r, now).Current.End;
                }
            }

            _store.Save(_state);
            return BuildView(now);
        }
    }

    public TurnsView DeleteRotation(string id)
    {
        lock (_lock)
        {
            var r = Find(id);
            _state.Rotations.Remove(r);
            _store.Save(_state);
            return BuildView(DateTime.Now);
        }
    }

    public TurnsView PauseRotation(string id)
    {
        lock (_lock)
        {
            var r = Find(id);
            if (!r.Paused)
            {
                r.Paused = true;
                r.PausedAt = DateTime.Now;
                _store.Save(_state);
            }
            return BuildView(DateTime.Now);
        }
    }

    public TurnsView ResumeRotation(string id)
    {
        lock (_lock)
        {
            var now = DateTime.Now;
            var r = Find(id);
            if (r.Paused)
            {
                var pausedAt = r.PausedAt ?? now;
                if (r.Mode == TurnsEngine.ModeSchedule)
                {
                    // Re-anchor so the holder that was active at pause keeps its turn.
                    var eval = TurnsEngine.EvaluateSchedule(r, pausedAt);
                    r.AnchorDate = now.Date;
                    r.FirstIndex = eval.Current.PersonIndex;
                    // PendingApplyAt is an absolute time — no adjustment needed.
                }
                else if (r.HeldSince.HasValue)
                {
                    // Keep the overdue clock from counting paused time.
                    r.HeldSince = r.HeldSince.Value - (now - pausedAt);
                }
                r.Paused = false;
                r.PausedAt = null;
                _store.Save(_state);
            }
            return BuildView(now);
        }
    }

    public TurnsView MarkDone(string id, string? note)
    {
        PendingToast? toast = null;
        TurnsView view;
        lock (_lock)
        {
            var r = Find(id);
            if (r.Paused)
                throw new TurnsError(400, "ERR_TURNS_PAUSED", "Rotation is paused.");
            var now = DateTime.Now;

            if (r.Mode == TurnsEngine.ModeQueue)
            {
                var holderId = r.People[Clamp(r.Current, r.People.Count)];
                AddRecord(r, holderId, "done", note, now, slot: null);

                int next;
                if (r.PendingPeople is { Count: > 0 } pending)
                {
                    var old = r.People;
                    var holderIdx = TurnsEngine.FindHolder(old, r.Current, pending);
                    r.People = pending;
                    r.PendingPeople = null;
                    next = holderIdx >= 0
                        ? TurnsEngine.NextAfter(holderIdx, r.People.Count)
                        : 0;
                }
                else
                {
                    next = TurnsEngine.NextAfter(r.Current, r.People.Count);
                }
                r.Current = next;
                r.HeldSince = now;
                toast = MaybeNotify(r, "done");
            }
            else
            {
                var eval = TurnsEngine.EvaluateSchedule(r, now);
                var holderId = r.People[eval.Current.PersonIndex];
                AddRecord(r, holderId, "slot", note, now, slot: eval.Current.Index);
            }

            _store.Save(_state);
            view = BuildView(now);
        }
        ShowToast(toast);
        return view;
    }

    public TurnsView SkipTurn(string id, string? note)
    {
        PendingToast? toast = null;
        TurnsView view;
        lock (_lock)
        {
            var r = Find(id);
            if (r.Mode != TurnsEngine.ModeQueue)
                throw new TurnsError(400, "ERR_TURNS_MODE", "Skip is only available for queue rotations.");
            if (r.Paused)
                throw new TurnsError(400, "ERR_TURNS_PAUSED", "Rotation is paused.");
            var now = DateTime.Now;

            var holderId = r.People[Clamp(r.Current, r.People.Count)];
            AddRecord(r, holderId, "skip", note, now, slot: null);

            if (r.PendingPeople is { Count: > 0 } pending)
            {
                var old = r.People;
                var holderIdx = TurnsEngine.FindHolder(old, r.Current, pending);
                r.People = pending;
                r.PendingPeople = null;
                r.Current = holderIdx >= 0 ? holderIdx : 0;
            }

            if (r.CarryOver)
            {
                (r.People, r.Current) = TurnsEngine.CarryOverSkip(r.People, r.Current);
            }
            else
            {
                r.Current = TurnsEngine.NextAfter(r.Current, r.People.Count);
            }

            r.HeldSince = now;
            toast = MaybeNotify(r, "skip");

            _store.Save(_state);
            view = BuildView(now);
        }
        ShowToast(toast);
        return view;
    }

    // ---------------------------------------------------------------- internals

    private Rotation BuildNewRotation(RotationInput input, DateTime now)
    {
        var people = input.People.ToList();
        var first = Clamp(input.FirstIndex, people.Count);
        var mode = input.Mode;
        return new Rotation
        {
            Id = NewId(),
            Name = input.Name.Trim(),
            Mode = mode,
            People = people,
            FirstIndex = first,
            AnchorDate = (input.AnchorDate ?? now).Date,
            IntervalDays = Math.Max(1, input.IntervalDays),
            SkipWeekends = input.SkipWeekends,
            CarryOver = input.CarryOver,
            Notify = input.Notify,
            OverdueAfterDays = Math.Max(0, input.OverdueAfterDays),
            Current = first,
            HeldSince = mode == TurnsEngine.ModeQueue ? now : (DateTime?)null,
            CreatedAt = now
        };
    }

    private void ValidateInput(RotationInput input, bool modeMustBeValid)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
            throw new TurnsError(400, "ERR_TURNS_NAME", "A name is required.");
        if (input.People.Count == 0)
            throw new TurnsError(400, "ERR_TURNS_PEOPLE", "Add at least one person to the rotation.");
        var unknown = input.People
            .Where(pid => !_state.People.Any(p => p.Id == pid))
            .ToList();
        if (unknown.Count > 0)
            throw new TurnsError(400, "ERR_TURNS_UNKNOWN_PERSON", "Unknown person in the rotation.");
        if (modeMustBeValid && input.Mode is not (TurnsEngine.ModeSchedule or TurnsEngine.ModeQueue))
            throw new TurnsError(400, "ERR_TURNS_MODE", "Mode must be \"schedule\" or \"queue\".");
        if (input.IntervalDays < 1)
            throw new TurnsError(400, "ERR_TURNS_INTERVAL", "Interval must be at least 1 day.");
        if (input.OverdueAfterDays < 0)
            throw new TurnsError(400, "ERR_TURNS_OVERDUE", "Overdue threshold cannot be negative.");
        if (input.FirstIndex < 0 || input.FirstIndex >= input.People.Count)
            throw new TurnsError(400, "ERR_TURNS_FIRST", "First person is out of range.");
    }

    private void AddRecord(Rotation r, string person, string action, string? note, DateTime at, int? slot)
    {
        r.History.Add(new TurnRecord
        {
            Person = person,
            Action = action,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            At = at,
            Slot = slot
        });
        if (r.History.Count > MaxHistory)
            r.History.RemoveRange(0, r.History.Count - MaxHistory);
    }

    private sealed record PendingToast(string Title, string Body);

    // Called under _lock: only builds the text. The toast is shown by ShowToast after the lock is released.
    private PendingToast? MaybeNotify(Rotation r, string action)
    {
        if (!r.Notify || r.People.Count == 0) return null;
        try
        {
            var idx = Clamp(r.Current, r.People.Count);
            var name = PersonName(r.People[idx]);
            var body = action == "skip" ? $"Turn skipped — now {name}'s turn" : $"Now {name}'s turn";
            return new PendingToast(r.Name, body);
        }
        catch
        {
            // Toast delivery must never break the handoff.
            return null;
        }
    }

    private static void ShowToast(PendingToast? toast)
    {
        if (toast is null) return;
        try
        {
            var messageId = ToastStore.Save(toast.Title, toast.Body, "/turns");
            ToastService.Show(toast.Title, toast.Body, messageId);
        }
        catch
        {
            // Toast delivery must never break the handoff.
        }
    }

    private TurnsView BuildView(DateTime now)
    {
        var people = _state.People.Select(p => new PersonView
        {
            Id = p.Id,
            Name = p.Name,
            UsedIn = _state.Rotations
                .Where(r => r.People.Contains(p.Id)
                    || r.PendingPeople?.Contains(p.Id) == true
                    || r.PendingSchedule?.People.Contains(p.Id) == true)
                .Select(r => r.Name)
                .ToList()
        }).ToList();

        var rotations = _state.Rotations.Select(r => BuildRotationView(r, now)).ToList();
        return new TurnsView { People = people, Rotations = rotations };
    }

    private RotationView BuildRotationView(Rotation r, DateTime now)
    {
        // While paused the clock is frozen at the pause moment.
        var at = r.Paused && r.PausedAt.HasValue ? r.PausedAt.Value : now;
        var view = new RotationView
        {
            Id = r.Id,
            Name = r.Name,
            Mode = r.Mode,
            Paused = r.Paused,
            CreatedAt = r.CreatedAt,
            People = r.People.ToList(),
            HasPending = r.PendingPeople is not null || r.PendingSchedule is not null,
            PendingPeople = r.PendingPeople,
            PendingSchedule = r.PendingSchedule,
            AnchorDate = r.AnchorDate,
            FirstIndex = r.FirstIndex,
            IntervalDays = r.IntervalDays,
            SkipWeekends = r.SkipWeekends,
            CarryOver = r.CarryOver,
            Notify = r.Notify,
            OverdueAfterDays = r.OverdueAfterDays,
            HistoryCount = r.History.Count,
            CurrentIndex = Clamp(r.Current, Math.Max(1, r.People.Count))
        };

        if (r.People.Count == 0) return view;

        if (r.Mode == TurnsEngine.ModeSchedule)
        {
            var eval = TurnsEngine.EvaluateSchedule(r, at, NextUpCount);
            var current = eval.Current;
            var holderId = r.People.Count > 0 ? r.People[Clamp(current.PersonIndex, r.People.Count)] : null;
            // Time-based, not index-based: slot indices are renumbered when the
            // anchor is rewritten (pause/resume), but a record stamped at or
            // after the current slot's start can only belong to it.
            var done = r.History.Any(h => h.Action == "slot" && h.At >= current.Start);

            view.HolderId = holderId;
            view.CurrentIndex = Clamp(current.PersonIndex, r.People.Count);
            view.Since = current.Start;
            view.Until = current.End;
            view.NotStarted = eval.NotStarted;
            view.Done = done;
            view.Overdue = !r.Paused && TurnsEngine.ScheduleOverdue(r, current, at, done);
            view.NextUp = eval.Next.Select(s => Upcoming(s, r)).ToList();
        }
        else
        {
            var holderId = r.People[Clamp(r.Current, r.People.Count)];
            view.HolderId = holderId;
            view.Since = r.HeldSince;
            view.Overdue = !r.Paused && TurnsEngine.QueueOverdue(r, at);
            view.NextUp = Enumerable.Range(0, NextUpCount)
                .Select(i => r.People[(r.Current + 1 + i) % r.People.Count])
                .Distinct()
                .Select(pid => new UpcomingView { PersonId = pid, Name = PersonName(pid) })
                .ToList();
        }

        return view;
    }

    private UpcomingView Upcoming(SlotWindow slot, Rotation r)
    {
        var pid = r.People[Clamp(slot.PersonIndex, r.People.Count)];
        return new UpcomingView { PersonId = pid, Name = PersonName(pid), Start = slot.Start, End = slot.End };
    }

    private string PersonName(string personId)
        => _state.People.FirstOrDefault(p => p.Id == personId)?.Name ?? personId;

    private Rotation Find(string id)
    {
        var r = _state.Rotations.FirstOrDefault(x => x.Id == id);
        if (r is null)
            throw new TurnsError(404, "ERR_TURNS_NOT_FOUND", "Rotation not found.");
        return r;
    }

    private static bool SameSequence(List<string> a, List<string> b)
        => a.Count == b.Count && a.SequenceEqual(b);

    private static int Clamp(int value, int count)
        => count <= 0 ? 0 : ((value % count) + count) % count;

    private static string NewId() => System.Guid.NewGuid().ToString("N")[..8];
}
