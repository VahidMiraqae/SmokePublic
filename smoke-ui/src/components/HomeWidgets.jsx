import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { Copy } from 'lucide-react'
import { timeTrackerApi } from '../api.js'
import { kvGet, kvRefresh } from '../lib/serverStore.js'
import { DEFAULT, USAGE_KEY, WINDOWS, analyse, fmt, hm, wholeUsage } from '../lib/usagePlanner.js'
import { loadTodos, mutateTodos, TODOS_EVENT } from '../lib/todoWatcher.js'
import { useToast } from './Toast.jsx'
import { usePollWhenVisible } from '../lib/usePolling.js'
import Loading from './Loading.jsx'

const card = { border: '1px solid var(--border)', borderRadius: 8, padding: 14, background: 'var(--surface)' }
const title = { fontWeight: 600, marginBottom: 10, display: 'flex', justifyContent: 'space-between', alignItems: 'baseline' }
const toneColor = { ok: '#16a34a', warn: '#d97706', danger: '#dc2626' }
const hms = (sec) => {
  sec = Math.max(0, Math.floor(sec))
  return [Math.floor(sec / 3600), Math.floor(sec / 60) % 60, sec % 60].map((n) => String(n).padStart(2, '0')).join(':')
}

function Widget({ name, to, children }) {
  return (
    <div style={card}>
      <div style={title}><span>{name}</span><Link to={to} className="text-secondary">Open</Link></div>
      {children}
    </div>
  )
}

// Next start time for each window, from the same planner the Usage page uses.
export function UsageWidget() {
  const [now, setNow] = useState(Date.now())
  const [ready, setReady] = useState(false)
  useEffect(() => {
    // Same refresh as the Usage page: pick up reports and saves made elsewhere, on mount and every 30 seconds.
    const refresh = () => kvRefresh(USAGE_KEY).then(() => setNow(Date.now())).finally(() => setReady(true))
    refresh()
    const t = setInterval(refresh, 30 * 1000)
    return () => clearInterval(t)
  }, [])
  const saved = kvGet(USAGE_KEY, {})
  const data = {
    five: { ...DEFAULT.five, ...saved.five },
    week: { ...DEFAULT.week, ...saved.week },
    active: { ...DEFAULT.active, ...saved.active },
  }
  const pairs = WINDOWS.map((win) => ({ win, a: analyse(win, data[win.key], now, data.active) }))
  const whole = wholeUsage(pairs)
  return (
    <Widget name="Usage" to="/usage">
      {!ready && <Loading label="usage" />}
      {whole && (
        <div style={{ marginBottom: 12 }}>
          <div className="text-secondary">Whole usage</div>
          <div>
            <span style={{ fontSize: 22, fontWeight: 600 }}>{whole.used}% used</span>
            <span className="text-secondary"> · on pace {whole.onPace.toFixed(0)}%</span>
          </div>
          <div style={{ color: toneColor[whole.status.tone] }}>{whole.status.text}</div>
        </div>
      )}
      {pairs.map(({ win, a }) => {
        return (
          <div key={win.key} style={{ marginBottom: 10 }}>
            <div className="text-secondary">{win.label}</div>
            {!a || a.tooFar || a.noActive ? (
              <div className="text-secondary">{a?.noActive ? 'No active hours.' : 'Not set.'}</div>
            ) : (
              <>
                <div>
                  <span style={{ fontSize: 22, fontWeight: 600 }}>{a.now ? 'Now' : fmt(a.resumeAt, now)}</span>
                  <span className="text-secondary" title={`Reset in ${hm(a.left)}`}> {a.now ? 'continue' : 'start using next'} · {a.used.toFixed(0)}% used</span>
                </div>
                <div style={{ color: toneColor[a.status.tone] }}>{a.status.text}</div>
              </>
            )}
          </div>
        )
      })}
    </Widget>
  )
}

// Today's Time Tracker status, read-only. Refreshes every 15 seconds like the Time page.
export function TimeWidget() {
  const [snap, setSnap] = useState(null)
  const [error, setError] = useState('')
  const [fetchedAt, setFetchedAt] = useState(0)
  const [now, setNow] = useState(Date.now())
  const load = () => timeTrackerApi.status()
    .then((r) => { setSnap(r.snapshot); setFetchedAt(Date.now()); setError('') })
    .catch((e) => setError(e.message))
  useEffect(() => {
    load()
    const b = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(b)
  }, [])
  usePollWhenVisible(load, 15000)
  const since = (now - fetchedAt) / 1000
  const STATUS = ['Not started', 'Working', 'On break', 'Day ended']
  return (
    <Widget name="Time" to="/timetracker">
      {!snap && !error && <Loading label="time" />}
      {error && <div style={{ color: '#dc2626' }}>{error}</div>}
      {snap && (
        <>
          <div style={{ fontSize: 22, fontWeight: 600 }}>{STATUS[snap.status] || 'Unknown'}</div>
          <div className="text-secondary">
            Worked {hms(snap.totalWorkSeconds + (snap.status === 1 ? since : 0))} · breaks {snap.breakCount}
          </div>
        </>
      )}
    </Widget>
  )
}

// Open todos. Ticking one marks it done, the same save the Todos page makes.
export function TodosWidget() {
  const toast = useToast()
  const [list, setList] = useState(loadTodos)
  useEffect(() => {
    const r = () => setList(loadTodos())
    window.addEventListener(TODOS_EVENT, r)
    return () => window.removeEventListener(TODOS_EVENT, r)
  }, [])
  const open = list.filter((t) => !t.done).slice(0, 6)
  const [saving, setSaving] = useState(false)
  const toggle = (t) => {
    if (saving) return
    setSaving(true)
    mutateTodos((all) => all.map((x) => (x.id === t.id ? { ...x, done: true } : x)))
      .catch((e) => toast(`Todo not saved: ${e.message}`, 'error'))
      .finally(() => setSaving(false))
  }
  return (
    <Widget name={`Todos (${list.filter((t) => !t.done).length} open)`} to="/todos">
      {open.length === 0 && <div className="text-secondary">Nothing open.</div>}
      {open.map((t) => (
        <label key={t.id} className="flex gap-8 items-center" style={{ padding: '3px 0' }}>
          <input type="checkbox" checked={false} disabled={saving} onChange={() => toggle(t)} />
          <span>{t.text}</span>
        </label>
      ))}
    </Widget>
  )
}

// Snippets you can copy with one click.
export function SnippetsWidget() {
  const toast = useToast()
  const list = kvGet('ashort.snippets', [])
  const copy = (s) => navigator.clipboard.writeText(s.text)
    .then(() => toast('Copied', 'success'), (e) => toast(`Copy failed: ${e.message}`, 'error'))
  return (
    <Widget name="Snippets" to="/snippets">
      {list.length === 0 && <div className="text-secondary">No snippets yet.</div>}
      {list.slice(0, 6).map((s) => (
        <div key={s.id} className="flex gap-8 items-center" style={{ justifyContent: 'space-between', padding: '3px 0' }}>
          <span>{s.name}</span>
          <button className="btn btn-ghost btn-icon btn-sm" onClick={() => copy(s)} title="Copy"><Copy /></button>
        </div>
      ))}
    </Widget>
  )
}
