// Token-usage planner shared by the Usage page and the Home widget. Each window
// only needs its next reset: a clock time for the 5-hour window, a weekday and
// clock time for the weekly one. With the percent already used, it suggests when
// to start using again so the allowance is not gone before the reset.

export const HOUR = 60 * 60 * 1000
export const DAY_NAMES = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']
export const USAGE_KEY = 'ashort.usage'
export const DEFAULT = {
  five: { time: '', used: '' },
  week: { day: '', time: '', used: '' },
  active: { start: '08:00', end: '18:00', days: [6, 0, 1, 2, 3] },
}
export const pad = (n) => String(n).padStart(2, '0')
// Percentage points kept back from the allowance. Resume and budget leave this much unused.
export const RESERVE_PCT = 10

// Next moment after `now` at the given "HH:mm" local time. `day` is a weekday
// index (0 = Sunday) or null for the next occurrence of that clock time.
export function nextAt(now, time, day) {
  const [h, m] = time.split(':').map(Number)
  const d = new Date(now)
  d.setHours(h, m, 0, 0)
  const ahead = day === null ? 0 : (day - d.getDay() + 7) % 7
  d.setDate(d.getDate() + ahead)
  if (d.getTime() <= now) d.setDate(d.getDate() + (day === null ? 1 : 7))
  return d.getTime()
}

export const WINDOWS = [
  {
    key: 'five', label: '5-hour window', length: 5 * HOUR,
    resetAt: (c, now) => (c.time ? nextAt(now, c.time, null) : null),
  },
  {
    key: 'week', label: 'Weekly window', length: 7 * 24 * HOUR,
    resetAt: (c, now) => (c.time && c.day !== '' ? nextAt(now, c.time, Number(c.day)) : null),
  },
]

// Time shown as "HH:mm" today, or "Ddd HH:mm" on another day.
export function fmt(t, now) {
  const d = new Date(t)
  const clock = `${pad(d.getHours())}:${pad(d.getMinutes())}`
  const sameDay = d.toDateString() === new Date(now).toDateString()
  return sameDay ? clock : `${DAY_NAMES[d.getDay()].slice(0, 3)} ${clock}`
}

// Countdown like "2h 14m" or "3d 4h 05m".
export function hm(ms) {
  const total = Math.max(0, Math.round(ms / 60000))
  const d = Math.floor(total / 1440)
  const h = Math.floor((total % 1440) / 60)
  const m = total % 60
  return d ? `${d}d ${h}h ${pad(m)}m` : `${h}h ${pad(m)}m`
}

// Milliseconds between from and to that fall on an active day and inside the active hours.
export function activeBetween(from, to, sched) {
  const [sh, sm] = sched.start.split(':').map(Number)
  const [eh, em] = sched.end.split(':').map(Number)
  let total = 0
  const day = new Date(from)
  day.setHours(0, 0, 0, 0)
  while (day.getTime() < to) {
    if (sched.days.includes(day.getDay())) {
      const open = new Date(day).setHours(sh, sm, 0, 0)
      const close = new Date(day).setHours(eh, em, 0, 0)
      total += Math.max(0, Math.min(close, to) - Math.max(open, from))
    }
    day.setDate(day.getDate() + 1)
  }
  return total
}

// First moment at which the active time since `from` reaches `target` milliseconds.
export function timeAtActive(from, to, target, sched) {
  let lo = from
  let hi = to
  for (let i = 0; i < 60 && hi - lo > 1000; i++) {
    const mid = (lo + hi) / 2
    if (activeBetween(from, mid, sched) >= target) hi = mid
    else lo = mid
  }
  return hi
}

export function analyse(win, cfg, now, sched) {
  const resetAt = win.resetAt(cfg, now)
  const used = Number(cfg.used)
  if (!resetAt || cfg.used === '' || Number.isNaN(used)) return null
  const left = resetAt - now
  if (left > win.length) return { tooFar: true }
  // Pace counts only active time: the share of the window's active time that has passed.
  const start = resetAt - win.length
  const activeTotal = activeBetween(start, resetAt, sched)
  if (activeTotal === 0) return { noActive: true }
  const pct = Math.min(100, Math.max(0, used))
  const remaining = 100 - pct
  const elapsedPct = (activeBetween(start, now, sched) / activeTotal) * 100
  const activeHoursLeft = Math.max(activeBetween(now, resetAt, sched) / HOUR, 1 / 60)
  const perHour = Math.max(0, remaining - RESERVE_PCT) / activeHoursLeft
  // Resume once the active time in the window covers the share already used plus the reserve.
  const target = pct === 0 ? 0 : Math.min(100, pct + RESERVE_PCT)
  const resumeAt = timeAtActive(start, resetAt, (activeTotal * target) / 100, sched)
  const aheadBy = pct - elapsedPct
  let status
  if (remaining <= 0) status = { text: 'Allowance used up. Wait for the reset.', tone: 'danger' }
  else if (aheadBy > 5) status = { text: 'Too fast. Slow down now.', tone: 'danger' }
  else if (aheadBy > 0) status = { text: 'Ahead of pace. Ease off.', tone: 'warn' }
  else if (aheadBy > -RESERVE_PCT) status = { text: 'On pace. Keep the reserve.', tone: 'ok' }
  else status = { text: 'Under pace. Headroom left.', tone: 'ok' }
  return { resetAt, resumeAt, used: pct, remaining, left, elapsedPct, perHour, status, now: resumeAt <= now }
}

// Whole usage across all windows: the window furthest ahead of its pace gives the
// real usage and the on-pace share. `pairs` is [{ win, a }] from analyse().
export function wholeUsage(pairs) {
  const valid = pairs.filter((p) => p.a && !p.a.tooFar && !p.a.noActive)
  if (valid.length === 0) return null
  const gapOf = (p) => p.a.used - p.a.elapsedPct
  const { win, a } = valid.reduce((x, y) => (gapOf(y) > gapOf(x) ? y : x))
  return { used: a.used, onPace: a.elapsedPct, gap: a.used - a.elapsedPct, label: win.label, status: a.status }
}

export const toneColor = { ok: '#16a34a', warn: '#d97706', danger: '#dc2626' }
