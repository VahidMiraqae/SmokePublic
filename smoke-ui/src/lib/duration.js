// Mirrors AShort/Jira/Services/DurationFormat.cs so the UI can tick timers
// locally instead of re-fetching the whole table every second.
//
// Compact text: at most the two highest-order non-zero units ("2d 3h",
// "4h 12m", "29m 42s"). The second unit is dropped when zero, and when the
// leading unit is large enough that it would be noise.

const HOURS_PER_WORK_DAY = 8
const HOURS_PER_CALENDAR_DAY = 24
const MAX_DAYS_FOR_HOURS = 30
const MAX_HOURS_FOR_MINUTES = 10

function format(seconds, hoursPerDay) {
  const total = Math.max(0, Math.floor(seconds))
  const s = total % 60
  const totalMinutes = Math.floor(total / 60)
  const m = totalMinutes % 60
  const totalHours = Math.floor(totalMinutes / 60)
  const h = totalHours % hoursPerDay
  const d = Math.floor(totalHours / hoursPerDay)

  if (d !== 0) return h !== 0 && d < MAX_DAYS_FOR_HOURS ? `${d}d ${h}h` : `${d}d`
  if (h !== 0) return m !== 0 && h < MAX_HOURS_FOR_MINUTES ? `${h}h ${m}m` : `${h}h`
  if (m !== 0) return s !== 0 ? `${m}m ${s}s` : `${m}m`
  return `${s}s`
}

// Work-day convention, used for all tracked/logged durations.
export function formatDuration(seconds) {
  return format(seconds, HOURS_PER_WORK_DAY)
}

// Real 24-hour days, used for elapsed time since creation/update.
// The bare duration is shown; no "ago" suffix.
export function formatAgo(isoString) {
  if (!isoString) return ''
  const then = new Date(isoString).getTime()
  if (Number.isNaN(then)) return ''
  return format((Date.now() - then) / 1000, HOURS_PER_CALENDAR_DAY)
}
