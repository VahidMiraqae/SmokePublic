// The working day of the Time page, as plain values: { day, status, since, work, brk, breaks, dayStart, dayEnd }.
// `status` is an index into STATUS. `since` is when the running work or break began (ms); the seconds before it are in
// `work` and `brk`.
export const STATUS = [
  { label: 'Not started', tone: '' },
  { label: 'Working', tone: 'ok' },
  { label: 'On break', tone: 'warn' },
  { label: 'Day ended', tone: 'done' },
]

export const freshDay = (day) => ({ day, status: 0, since: 0, work: 0, brk: 0, breaks: 0, dayStart: 0, dayEnd: 0 })

// Seconds worked and on break up to the moment t, the running part included.
export function totals(d, t) {
  const running = d.status === 1 || d.status === 2 ? (t - d.since) / 1000 : 0
  return { work: d.work + (d.status === 1 ? running : 0), brk: d.brk + (d.status === 2 ? running : 0) }
}

// Each step names the states it can be taken from, so a button pressed on an old screen changes nothing.
const STEPS = {
  start: { from: [0], to: (d, t) => ({ ...freshDay(d.day), status: 1, since: t, dayStart: t }) },
  startBreak: { from: [1], to: (d, t) => ({ ...d, ...totals(d, t), status: 2, since: t, breaks: d.breaks + 1 }) },
  endBreak: { from: [2], to: (d, t) => ({ ...d, ...totals(d, t), status: 1, since: t }) },
  end: { from: [1, 2], to: (d, t) => ({ ...d, ...totals(d, t), status: 3, since: 0, dayEnd: t }) },
  // Undoes an end by mistake. Work goes on from now; the time the day was ended is not counted.
  reopen: { from: [3], to: (d, t) => ({ ...d, status: 1, since: t, dayEnd: 0 }) },
}

// The day after a step, or the same day when the step does not fit its state.
export function takeStep(d, name, t) {
  const step = STEPS[name]
  return step.from.includes(d.status) ? step.to(d, t) : d
}

export function hms(sec) {
  sec = Math.max(0, Math.floor(sec))
  return [Math.floor(sec / 3600), Math.floor(sec / 60) % 60, sec % 60].map((n) => String(n).padStart(2, '0')).join(':')
}
