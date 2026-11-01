using System;
using System.Collections.Generic;

namespace AShort.Turns.Models;

public class Person
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class TurnRecord
{
    public string Person { get; set; } = string.Empty;

    /// <summary>"done" | "skip" (queue handoffs) | "slot" (schedule: a slot was marked done).</summary>
    public string Action { get; set; } = string.Empty;

    public string? Note { get; set; }

    public DateTime At { get; set; }

    /// <summary>Schedule only: the slot index this record belongs to.</summary>
    public int? Slot { get; set; }
}

/// <summary>
/// Staged schedule configuration, applied at <see cref="Rotation.PendingApplyAt"/>
/// (the end of the slot that was current when the edit was made). An absolute
/// time, so it stays valid across pause/resume re-anchoring. Keeps edits to
/// people/order/interval from shifting the turn mid-slot.
/// </summary>
public class PendingSchedule
{
    public List<string> People { get; set; } = new();
    public int FirstIndex { get; set; }
    public int IntervalDays { get; set; } = 1;
    public bool SkipWeekends { get; set; }
}

public class Rotation
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>"schedule" | "queue". Fixed at creation.</summary>
    public string Mode { get; set; } = Turns.Core.TurnsEngine.ModeSchedule;

    /// <summary>Ordered person ids; duplicates allowed (A, A, B = A holds two slots).</summary>
    public List<string> People { get; set; } = new();

    // -- schedule mode --
    /// <summary>Slot 0 starts here (date only).</summary>
    public DateTime? AnchorDate { get; set; }
    public int FirstIndex { get; set; }
    public int IntervalDays { get; set; } = 1;
    public bool SkipWeekends { get; set; }

    // -- queue mode --
    /// <summary>On skip, the skipped position is re-appended at the end (they owe it again).</summary>
    public bool CarryOver { get; set; }
    /// <summary>Push a toast when a queue handoff happens.</summary>
    public bool Notify { get; set; }
    /// <summary>People[] index currently holding the turn.</summary>
    public int Current { get; set; }
    public DateTime? HeldSince { get; set; }

    // -- staged changes (applied at the next handoff / slot boundary) --
    public List<string>? PendingPeople { get; set; }

    public PendingSchedule? PendingSchedule { get; set; }
    public DateTime? PendingApplyAt { get; set; }

    // -- both modes --
    /// <summary>Days before the current turn shows as overdue. 0 = off.</summary>
    public int OverdueAfterDays { get; set; } = 2;
    public bool Paused { get; set; }
    public DateTime? PausedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<TurnRecord> History { get; set; } = new();
}

public class TurnsState
{
    public List<Person> People { get; set; } = new();
    public List<Rotation> Rotations { get; set; } = new();
}
