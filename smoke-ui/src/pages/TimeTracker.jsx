import { useEffect, useState } from 'react'
import { Coffee, ExternalLink, Play, RefreshCw, Square } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import Loading from '../components/Loading.jsx'
import { timeTrackerApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import { todayInputValue } from '../lib/dateFmt.js'

const STATUS = [
  ['Not started', '#6b7280'],
  ['Working', '#16a34a'],
  ['On break', '#d97706'],
  ['Day ended', '#2563eb'],
]
const utc = (s) => (s && !/[zZ]|[+-]\d\d:\d\d$/.test(s) ? `${s}Z` : s)
const hms = (sec) => {
  sec = Math.max(0, Math.floor(sec))
  return [Math.floor(sec / 3600), Math.floor(sec / 60) % 60, sec % 60].map((n) => String(n).padStart(2, '0')).join(':')
}
const clock = (ms) => new Date(ms).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
const big = { fontSize: 28, fontWeight: 600, fontVariantNumeric: 'tabular-nums' }
const card = { border: '1px solid var(--border)', borderRadius: 8, padding: 14, background: 'var(--surface)' }
const grid = { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(220px, 1fr))', gap: 12 }
const heading = { fontSize: 15, fontWeight: 600, margin: '0 0 10px' }

// Smoke's own tracker. Kept per day on the Smoke backend; a new day starts empty.
// status is an index into STATUS. since is when the current work or break segment started (ms).
const LOCAL_KEY = 'ashort.timetracker.local'

function freshDay() {
  return { day: todayInputValue(), status: 0, since: 0, work: 0, brk: 0, breaks: 0, dayStart: 0, dayEnd: 0 }
}

function currentDay() {
  const s = kvGet(LOCAL_KEY, null)
  return s && s.day === todayInputValue() ? s : freshDay()
}

// Adds the running segment to its total, up to time t.
function accrue(s, t) {
  const secs = (t - s.since) / 1000
  return { ...s, work: s.work + (s.status === 1 ? secs : 0), brk: s.brk + (s.status === 2 ? secs : 0) }
}

// Ticks once a second. Only this child re-renders on each tick, not the page.
function LocalTracker() {
  const [s, setS] = useState(currentDay)
  const [now, setNow] = useState(Date.now())
  useEffect(() => {
    const b = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(b)
  }, [])

  const save = (next) => { kvSet(LOCAL_KEY, next); setS(next) }
  const start = () => { const t = Date.now(); save({ ...freshDay(), status: 1, since: t, dayStart: t }) }
  const startBreak = () => { const t = Date.now(); const c = currentDay(); save({ ...accrue(c, t), status: 2, since: t, breaks: c.breaks + 1 }) }
  const resume = () => { const t = Date.now(); save({ ...accrue(currentDay(), t), status: 1, since: t }) }
  const end = () => { const t = Date.now(); save({ ...accrue(currentDay(), t), status: 3, since: 0, dayEnd: t }) }
  // Undoes an end by mistake. Work resumes now; the time the day was ended is not counted.
  const resumeDay = () => { const t = Date.now(); save({ ...currentDay(), status: 1, since: t, dayEnd: 0 }) }

  const v = s.day === todayInputValue() ? s : freshDay()
  const live = (v.status === 1 || v.status === 2) ? (now - v.since) / 1000 : 0
  const work = v.work + (v.status === 1 ? live : 0)
  const brk = v.brk + (v.status === 2 ? live : 0)
  const [label, color] = STATUS[v.status]

  return (
    <>
      <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginBottom: 12 }}>
        {v.status === 0 && <button className="btn btn-primary" onClick={start}><Play /> Start day</button>}
        {v.status === 1 && <button className="btn btn-secondary" onClick={startBreak}><Coffee /> Start break</button>}
        {v.status === 2 && <button className="btn btn-primary" onClick={resume}><Play /> End break</button>}
        {(v.status === 1 || v.status === 2) && <button className="btn btn-secondary" onClick={end}><Square /> End day</button>}
        {v.status === 3 && <button className="btn btn-primary" onClick={resumeDay}><Play /> Resume day</button>}
      </div>
      <div style={grid}>
        <div style={card}><div className="text-secondary">Status</div><div style={{ ...big, color }}>{label}</div></div>
        <div style={card}><div className="text-secondary">Worked today</div><div style={big}>{hms(work)}</div></div>
        <div style={card}><div className="text-secondary">Breaks ({v.breaks})</div><div style={big}>{hms(brk)}</div></div>
        <div style={card}>
          <div className="text-secondary">Day started</div>
          <div style={big}>{v.dayStart ? clock(v.dayStart) : '—'}</div>
          {v.dayEnd ? <div className="text-secondary">ended {clock(v.dayEnd)}</div> : null}
        </div>
      </div>
    </>
  )
}

// The running counters tick every second. Only this child re-renders on each tick, not the page.
function RunningCounters({ snap, fetchedAt }) {
  const [now, setNow] = useState(Date.now())
  useEffect(() => {
    const b = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(b)
  }, [])

  // The snapshot is a moment in time; tick the running counter locally between refreshes.
  const since = (now - fetchedAt) / 1000
  const work = snap.totalWorkSeconds + (snap.status === 1 ? since : 0)
  const brk = snap.totalBreakSeconds + (snap.status === 2 ? since : 0)
  return (
    <>
      <div style={card}><div className="text-secondary">Worked today</div><div style={big}>{hms(work)}</div></div>
      <div style={card}><div className="text-secondary">Breaks ({snap.breakCount})</div><div style={big}>{hms(brk)}</div></div>
    </>
  )
}

// The Time Tracker site, read-only. It needs an account: a Vault entry named "Time Tracker".
function ExternalStatus() {
  const [snap, setSnap] = useState(null)
  const [fetchedAt, setFetchedAt] = useState(0)
  const [error, setError] = useState('')
  const { busy, run } = useAsyncAction(useToast())

  const load = () => timeTrackerApi.status()
    .then((r) => { setSnap(r.snapshot); setFetchedAt(Date.now()); setError('') })
    .catch((e) => setError(e.message))

  // Runs one of the site's buttons. The site's own confirmation is repeated for ending the day.
  const act = (action) => {
    if (action === 'EndDay' && !confirm('Are you sure you want to end your day?\n\nOnce ended, you will not be able to add more time today.')) return
    run(async () => {
      const r = await timeTrackerApi.act(action)
      setSnap(r.snapshot); setFetchedAt(Date.now()); setError('')
    })
  }

  useEffect(() => {
    load()
    const a = setInterval(load, 15000)
    return () => clearInterval(a)
  }, [])

  if (!snap && !error) return <Loading label="time tracker site" />

  const [label, color] = snap ? STATUS[snap.status] || ['Unknown', '#6b7280'] : []

  return (
    <>
      <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginBottom: 12 }}>
        {snap && <>
          <button className="btn btn-primary" onClick={() => act('StartDay')} disabled={busy || snap.status !== 0}><Play /> Start day</button>
          <button className="btn btn-secondary" onClick={() => act('StartBreak')} disabled={busy || snap.status !== 1}><Coffee /> Start break</button>
          <button className="btn btn-primary" onClick={() => act('EndBreak')} disabled={busy || snap.status !== 2}><Play /> End break</button>
          <button className="btn btn-secondary" onClick={() => act('EndDay')} disabled={busy || (snap.status !== 1 && snap.status !== 2)}><Square /> End day</button>
        </>}
        <button className="btn btn-secondary" onClick={() => run(load)} disabled={busy}><RefreshCw /> Refresh</button>
        <button className="btn btn-secondary" onClick={() => window.open('https://timetracker.npgnasr.com/Time')}><ExternalLink /> Open site</button>
      </div>
      {error && <p style={{ color: '#dc2626' }}>{error}</p>}
      {snap && (
        <div style={grid}>
          <div style={card}><div className="text-secondary">Status</div><div style={{ ...big, color }}>{label}</div></div>
          <RunningCounters snap={snap} fetchedAt={fetchedAt} />
          <div style={card}>
            <div className="text-secondary">Day started</div>
            <div style={big}>{snap.dayStartUtc ? new Date(utc(snap.dayStartUtc)).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) : '—'}</div>
            {snap.dayEndUtc && <div className="text-secondary">ended {new Date(utc(snap.dayEndUtc)).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}</div>}
          </div>
        </div>
      )}
    </>
  )
}

export default function TimeTracker() {
  return (
    <>
      <PageHeader title="Time" subtitle="Track your day in Smoke. Connect a Time Tracker account to see that site here too." />
      <section style={{ marginBottom: 28 }}>
        <h2 style={heading}>Smoke</h2>
        <LocalTracker />
      </section>
      <section>
        <h2 style={heading}>Time Tracker site</h2>
        <ExternalStatus />
      </section>
    </>
  )
}
