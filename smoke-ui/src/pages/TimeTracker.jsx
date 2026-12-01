import { useEffect, useState } from 'react'
import { ExternalLink, RefreshCw } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import Loading from '../components/Loading.jsx'
import { timeTrackerApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'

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
const big = { fontSize: 28, fontWeight: 600, fontVariantNumeric: 'tabular-nums' }
const card = { border: '1px solid var(--border)', borderRadius: 8, padding: 14, background: 'var(--surface)' }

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

export default function TimeTracker() {
  const [snap, setSnap] = useState(null)
  const [fetchedAt, setFetchedAt] = useState(0)
  const [error, setError] = useState('')
  const { busy, run } = useAsyncAction(useToast())

  const load = () => timeTrackerApi.status()
    .then((r) => { setSnap(r.snapshot); setFetchedAt(Date.now()); setError('') })
    .catch((e) => setError(e.message))

  useEffect(() => {
    load()
    const a = setInterval(load, 15000)
    return () => clearInterval(a)
  }, [])

  if (!snap && !error) return <Loading label="time tracker" />

  const [label, color] = snap ? STATUS[snap.status] || ['Unknown', '#6b7280'] : []

  return (
    <>
      <PageHeader title="Time" subtitle="Your Time Tracker status for today (read-only)."
        actions={<>
          <button className="btn btn-secondary" onClick={() => run(load)} disabled={busy}><RefreshCw /> Refresh</button>
          <button className="btn btn-secondary" onClick={() => window.open('https://timetracker.npgnasr.com/Time')}><ExternalLink /> Open site</button>
        </>} />
      {error && <p style={{ color: '#dc2626' }}>{error}</p>}
      {snap && (
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(220px, 1fr))', gap: 12 }}>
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
