using System;
using System.Collections.Generic;
using System.Linq;
using Smoke.Turns.Models;

namespace Smoke.Turns.Core;

public class SlotWindow
{
    public int Index { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }

    /// <summary>People[] index holding this slot.</summary>
    public int PersonIndex { get; set; }
}

public class ScheduleEvaluation
{
    public SlotWindow Current { get; set; } = null!;

    /// <summary>True when now is before the first slot (future anchor).</summary>
    public bool NotStarted { get; set; }
    public List<SlotWindow> Next { get; set; } = new();
}

/// <summary>
/// Pure turn math. No I/O, no mutation of stored state — the manager applies
/// the results and persists.
/// </summary>
public static class TurnsEngine
{
    public const string ModeSchedule = "schedule";
    public const string ModeQueue = "queue";

    /// <summary>
    /// Walks the slot timeline from the anchor: slot 0 starts at the anchor,
    /// each slot spans <see cref="Rotation.IntervalDays"/> days back-to-back in the
    /// given order. If skipWeekends is on and a computed slot start falls on
    /// Sat/Sun, that start shifts to the following Monday.
    /// Returns the slot containing <paramref name="now"/> plus <paramref name="extra"/>
    /// following slots. Bounded walk: a 100-year-old anchor at a 1-day interval
    /// is ~36.5k iterations, still trivial.
    /// </summary>
    public static ScheduleEvaluation EvaluateSchedule(Rotation r, DateTime now, int extra = 3)
    {
        var anchor = (r.AnchorDate ?? now.Date).Date;
        var interval = Math.Max(1, r.IntervalDays);
        var count = r.People.Count;

        if (!r.SkipWeekends)
        {
            // Without weekend shifts, slot i starts at anchor + i * interval, so the current index is arithmetic.
            // The result matches the walk below: the current slot and at most one following slot.
            SlotWindow Unshifted(int i)
            {
                var s = anchor.AddDays(i * (double)interval);
                return new SlotWindow
                {
                    Index = i,
                    Start = s,
                    End = s.AddDays(interval),
                    PersonIndex = PersonIndexForSlot(r.FirstIndex, count, i)
                };
            }

            var notStartedNoSkip = now < anchor;
            var index = notStartedNoSkip ? 0 : (int)((now - anchor).Ticks / ((long)interval * TimeSpan.TicksPerDay));
            var next = new List<SlotWindow>();
            if (!notStartedNoSkip && extra > 0) next.Add(Unshifted(index + 1));
            return new ScheduleEvaluation { Current = Unshifted(index), NotStarted = notStartedNoSkip, Next = next };
        }

        const int cap = 400_000;
        var slots = new List<SlotWindow>(extra + 2);
        var start = anchor;
        while (slots.Count < cap)
        {
            var s = ShiftStartToWeekday(start, r.SkipWeekends);
            var slot = new SlotWindow
            {
                Index = slots.Count,
                Start = s,
                End = s.AddDays(interval),
                PersonIndex = PersonIndexForSlot(r.FirstIndex, count, slots.Count)
            };
            slots.Add(slot);
            if (s > now) break;
            start = slot.End;
        }

        var current = slots[^1];
        var notStarted = now < slots[0].Start;
        if (notStarted)
        {
            current = slots[0];
        }
        else
        {
            // last slot whose start is at or before now
            for (var i = slots.Count - 1; i >= 0; i--)
            {
                if (slots[i].Start <= now)
                {
                    current = slots[i];
                    break;
                }
            }
        }

        var nextIndex = notStarted ? 0 : current.Index;
        return new ScheduleEvaluation
        {
            Current = current,
            NotStarted = notStarted,
            Next = slots.Skip(nextIndex + 1).Take(extra).ToList()
        };
    }

    public static int PersonIndexForSlot(int firstIndex, int count, int slotIndex)
        => count == 0 ? -1 : (((firstIndex + slotIndex) % count) + count) % count;

    public static DateTime ShiftStartToWeekday(DateTime start, bool skipWeekends)
    {
        while (skipWeekends && (start.DayOfWeek == DayOfWeek.Saturday || start.DayOfWeek == DayOfWeek.Sunday))
            start = start.AddDays(1);
        return start;
    }

    /// <summary>
    /// Carry-over skip: the skipped position is re-appended at the end of the
    /// list so the person owes it again next cycle; the turn moves to the front.
    /// </summary>
    public static (List<string> People, int Current) CarryOverSkip(List<string> people, int current)
    {
        if (people.Count == 0) return (people, 0);
        current = ((current % people.Count) + people.Count) % people.Count;
        var list = new List<string>(people);
        var id = list[current];
        list.RemoveAt(current);
        list.Add(id);
        return (list, 0);
    }

    /// <summary>
    /// Re-locates the current holder in a replacement list after a staged
    /// people change: last matching position, or -1 when the holder was removed.
    /// </summary>
    public static int FindHolder(List<string> oldPeople, int oldCurrent, List<string> newPeople)
    {
        if (oldPeople.Count == 0) return -1;
        var id = oldPeople[((oldCurrent % oldPeople.Count) + oldPeople.Count) % oldPeople.Count];
        for (var i = newPeople.Count - 1; i >= 0; i--)
        {
            if (newPeople[i] == id) return i;
        }
        return -1;
    }

    /// <summary>Position after a handoff, given the holder's index in the (possibly new) list.</summary>
    public static int NextAfter(int holderIndex, int count)
        => count == 0 ? 0 : ((holderIndex + 1) % count + count) % count;

    /// <summary>
    /// A schedule slot is overdue when its start is at least OverdueAfterDays in
    /// the past and it has no "slot" record yet. Future slots (negative age)
    /// never qualify.
    /// </summary>
    public static bool ScheduleOverdue(Rotation r, SlotWindow current, DateTime now, bool done)
        => !done
           && r.OverdueAfterDays > 0
           && (now.Date - current.Start.Date).TotalDays >= r.OverdueAfterDays;

    public static bool QueueOverdue(Rotation r, DateTime now)
        => r.OverdueAfterDays > 0
           && r.HeldSince.HasValue
           && (now - r.HeldSince.Value).TotalDays >= r.OverdueAfterDays;
}
