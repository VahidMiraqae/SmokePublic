import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { Copy, Pin } from 'lucide-react'
import { notesApi, timeTrackerApi } from '../api.js'
import { kvGet, kvRefresh } from '../lib/serverStore.js'
import { DEFAULT, USAGE_KEY, WINDOWS, analyse, fmt, hm, wholeUsage } from '../lib/usagePlanner.js'
import { loadTodos, mutateTodos, TODOS_EVENT } from '../lib/todoWatcher.js'
import { useToast } from './Toast.jsx'
import { useCopy } from '../lib/useCopy.js'
import { fmtUtc } from '../lib/dateFmt.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import Loading from './Loading.jsx'

const toneClass = { ok: 'text-success', warn: 'text-warning', danger: 'text-danger' }
const hms = (sec) => {
  sec = Math.max(0, Math.floor(sec))
  return [Math.floor(sec / 3600), Math.floor(sec / 60) % 60, sec % 60].map((n) => String(n).padStart(2, '0')).join(':')
}

function Widget({ name, to, children }) {
  return (
    <section className="card">
      <h2 className="card-title"><Link to={to}>{name}</Link></h2>
      {children}
    </section>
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
        <div>
          <div className="text-secondary">Whole usage</div>
          <div>
            <span className="stat">{whole.used}% used</span>
            <span className="text-secondary"> · on pace {whole.onPace.toFixed(0)}%</span>
          </div>
          <div className={toneClass[whole.status.tone]}>{whole.status.text}</div>
        </div>
      )}
      {pairs.map(({ win, a }) => {
        return (
          <div key={win.key}>
            <div className="text-secondary">{win.label}</div>
            {!a || a.tooFar || a.noActive ? (
              <div className="text-secondary">{a?.noActive ? 'No active hours.' : 'Not set.'}</div>
            ) : (
              <>
                <div>
                  <span className="stat">{a.now ? 'Now' : fmt(a.resumeAt, now)}</span>
                  <span className="text-secondary" title={`Reset in ${hm(a.left)}`}> {a.now ? 'continue' : 'start using next'} · {a.used.toFixed(0)}% used</span>
                </div>
                <div className={toneClass[a.status.tone]}>{a.status.text}</div>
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
      {error && <div className={snap ? 'text-warning' : 'text-secondary'}>{error}</div>}
      {snap && (
        <>
          <div className="stat">{STATUS[snap.status] || 'Unknown'}</div>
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
        <label key={t.id} className="todo-text">
          <input type="checkbox" checked={false} disabled={saving} onChange={() => toggle(t)} />
          <span>{t.text}</span>
        </label>
      ))}
    </Widget>
  )
}

// The time now, here, in UTC and in the regions picked on the Clocks page. Shows minutes, so it wakes up when one starts.
export function ClocksWidget() {
  const [now, setNow] = useState(() => new Date())
  useEffect(() => {
    let timer
    const next = () => { timer = setTimeout(() => { setNow(new Date()); next() }, 60000 - (Date.now() % 60000)) }
    next()
    // A hidden page's timers can be held back, so catch up when it is looked at again.
    const seen = () => { if (document.visibilityState !== 'hidden') setNow(new Date()) }
    document.addEventListener('visibilitychange', seen)
    return () => { clearTimeout(timer); document.removeEventListener('visibilitychange', seen) }
  }, [])
  const twelve = kvGet('smoke.clocks.format', '24h') === '12h'
  const time = (timeZone) => new Intl.DateTimeFormat('en-GB', {
    timeZone, weekday: 'short', hour: twelve ? 'numeric' : '2-digit', minute: '2-digit', ...(twelve ? { hour12: true } : { hourCycle: 'h23' }),
  }).format(now)
  const rows = [['Local', undefined], ['UTC', 'UTC'], ...kvGet('smoke.clocks.zones', []).slice(0, 4).map((z) => [z.replace(/_/g, ' '), z])]
  return (
    <Widget name="Clocks" to="/clocks">
      {rows.map(([name, zone]) => (
        <div key={name} className="flex-between gap-8">
          <div className="row-text"><div>{name}</div></div>
          <span className="text-secondary" style={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>{time(zone)}</span>
        </div>
      ))}
    </Widget>
  )
}

// The notes at the top of the Notes page: pinned first, then the last changed. Titles only.
export function NotesWidget() {
  const [notes, setNotes] = useState(null)
  const [error, setError] = useState('')
  const load = () => notesApi.list().then((r) => { setNotes(r.notes); setError('') }).catch((e) => setError(e.message))
  useEffect(() => { load() }, [])
  usePollWhenVisible(load, 60000)
  const top = (notes ?? [])
    .toSorted((a, b) => (b.pinned - a.pinned) || (b.updatedUtc > a.updatedUtc) - (b.updatedUtc < a.updatedUtc))
    .slice(0, 6)
  return (
    <Widget name={notes ? `Notes (${notes.length})` : 'Notes'} to="/notes">
      {!notes && !error && <Loading label="notes" />}
      {error && <div className={notes ? 'text-warning' : 'text-secondary'}>{error}</div>}
      {notes?.length === 0 && <div className="text-secondary">No notes yet.</div>}
      {top.map((n) => (
        <div key={n.id} className="flex-between gap-8">
          <div className="row-text"><div>{n.pinned && <Pin aria-label="Pinned" size={12} />} {n.title || n.body?.trim().split('\n')[0].slice(0, 80) || 'Untitled'}</div></div>
          <span className="text-secondary" style={{ whiteSpace: 'nowrap' }}>{fmtUtc(n.updatedUtc)}</span>
        </div>
      ))}
    </Widget>
  )
}

// Snippets you can copy with one click.
export function SnippetsWidget() {
  const list = kvGet('smoke.snippets', [])
  const copyText = useCopy()
  const copy = (s) => copyText(s.text, `"${s.name}"`)
  return (
    <Widget name="Snippets" to="/snippets">
      {list.length === 0 && <div className="text-secondary">No snippets yet.</div>}
      {list.slice(0, 6).map((s) => (
        <div key={s.id} className="flex-between gap-8">
          <div className="row-text"><div>{s.name}</div></div>
          <button className="btn btn-ghost btn-icon btn-sm" onClick={() => copy(s)} title="Copy" aria-label={`Copy ${s.name}`}><Copy /></button>
        </div>
      ))}
    </Widget>
  )
}
