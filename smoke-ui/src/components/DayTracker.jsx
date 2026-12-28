import { useEffect, useState } from 'react'
import { Coffee, Play, Square } from 'lucide-react'
import { timeTrackerApi } from '../api.js'
import { STATUS, freshDay, hms, takeStep, totals } from '../lib/day.js'
import { kvGet, kvRefresh, kvSet } from '../lib/serverStore.js'
import { todayInputValue } from '../lib/dateFmt.js'
import { usePollWhenVisible } from '../lib/usePolling.js'

// The working day, on the Time page and on Home: Smoke's own (useSmokeDay) and the one of the Time Tracker site
// (useSiteDay), both in the shape of lib/day.js.

const KEY = 'smoke.timetracker.local'
const POLL_MS = 15000

// Kept per day on the Smoke backend; a new day starts empty.
function today() {
  const saved = kvGet(KEY, null)
  const day = todayInputValue()
  return saved && saved.day === day ? saved : freshDay(day)
}

export function useSmokeDay() {
  const [, setSeen] = useState(0)
  const refresh = () => kvRefresh(KEY).then(() => setSeen((n) => n + 1))
  useEffect(() => { refresh() }, [])
  usePollWhenVisible(refresh, POLL_MS)
  // A step is taken on the newest day: another window may have started or ended it since this one looked.
  const step = async (name) => {
    const t = Date.now()
    await kvRefresh(KEY)
    const now = today()
    const next = takeStep(now, name, t)
    if (next !== now) kvSet(KEY, next)
    setSeen((n) => n + 1)
  }
  return { day: today(), step }
}

const utcMs = (s) => (s ? new Date(/[zZ]|[+-]\d\d:\d\d$/.test(s) ? s : `${s}Z`).getTime() : 0)

// The site's answer is a moment in time, so its running part is counted from when it arrived.
const fromSnapshot = (snap) => ({
  status: snap.status,
  since: Date.now(),
  work: snap.totalWorkSeconds,
  brk: snap.totalBreakSeconds,
  breaks: snap.breakCount,
  dayStart: utcMs(snap.dayStartUtc),
  dayEnd: utcMs(snap.dayEndUtc),
})

export function useSiteDay() {
  const [day, setDay] = useState(null)
  const [error, setError] = useState('')
  const take = (r) => { setDay(fromSnapshot(r.snapshot)); setError('') }
  const load = () => timeTrackerApi.status().then(take).catch((e) => setError(e.message))
  useEffect(() => { load() }, [])
  usePollWhenVisible(load, POLL_MS)
  return { day, error, load, act: (action) => timeTrackerApi.act(action).then(take) }
}

const clock = (ms) => new Date(ms).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })

// The counters tick once a second. Only this part draws again, not the page around it.
export function DayClock({ day }) {
  const [now, setNow] = useState(Date.now)
  useEffect(() => {
    const id = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(id)
  }, [])
  const { work, brk } = totals(day, Math.max(now, day.since))
  const { label, tone } = STATUS[day.status] ?? { label: 'Unknown', tone: '' }
  return (
    <div className="day">
      <div className={`day-status ${tone}`}><span className="day-dot" aria-hidden="true" />{label}</div>
      <div className="day-time" title="Worked today">{hms(work)}</div>
      <dl className="facts">
        <div><dt>Breaks</dt><dd title={hms(brk)}>{day.breaks} · {hms(brk)}</dd></div>
        <div><dt>Started</dt><dd>{day.dayStart ? clock(day.dayStart) : '—'}</dd></div>
        <div><dt>Ended</dt><dd>{day.dayEnd ? clock(day.dayEnd) : '—'}</dd></div>
      </dl>
    </div>
  )
}

// Only the steps that fit the day as it is. `onReopen` is left out where an ended day cannot be opened again.
export function DayButtons({ status, busy = false, onStart, onStartBreak, onEndBreak, onEnd, onReopen }) {
  return (
    <div className="day-buttons">
      {status === 0 && <button className="btn btn-primary" onClick={onStart} disabled={busy}><Play /> Start day</button>}
      {status === 1 && <button className="btn btn-secondary" onClick={onStartBreak} disabled={busy}><Coffee /> Break</button>}
      {status === 2 && <button className="btn btn-primary" onClick={onEndBreak} disabled={busy}><Play /> End break</button>}
      {(status === 1 || status === 2) && <button className="btn btn-secondary" onClick={onEnd} disabled={busy}><Square /> End day</button>}
      {status === 3 && onReopen && <button className="btn btn-secondary" onClick={onReopen} disabled={busy}><Play /> Resume day</button>}
    </div>
  )
}

// Smoke's own day with its buttons.
export function SmokeDay() {
  const { day, step } = useSmokeDay()
  return (
    <>
      <DayClock day={day} />
      <DayButtons status={day.status} onStart={() => step('start')} onStartBreak={() => step('startBreak')}
        onEndBreak={() => step('endBreak')} onEnd={() => step('end')} onReopen={() => step('reopen')} />
    </>
  )
}
