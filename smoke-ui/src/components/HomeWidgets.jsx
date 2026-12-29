import { useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { Copy, Pin, Plus } from 'lucide-react'
import { notesApi } from '../api.js'
import { STATUS, hms, totals } from '../lib/day.js'
import { kvGet, kvRefresh } from '../lib/serverStore.js'
import { DEFAULT, USAGE_KEY, WINDOWS, analyse, fmt, hm } from '../lib/usagePlanner.js'
import { byDue, isOverdue, loadTodos, mutateTodos, newTodo, TODOS_EVENT } from '../lib/todoWatcher.js'
import { useToast } from './Toast.jsx'
import { useCopy } from '../lib/useCopy.js'
import { clickable } from '../lib/clickable.js'
import { fmtDateTime, fmtUtc } from '../lib/dateFmt.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { SmokeDay, useSiteDay } from './DayTracker.jsx'
import ErrorText from './ErrorText.jsx'
import Loading from './Loading.jsx'
import Panel from './Panel.jsx'
import UsageBar from './UsageBar.jsx'

const ROWS = 7

// A section in short. The title leads to it.
function Widget({ name, count, to, actions, children }) {
  return (
    <Panel title={<Link to={to}>{name}{count > 0 && <span className="panel-count">{count}</span>}</Link>} actions={actions}>{children}</Panel>
  )
}

// What is left out of a short list, as a way to the whole of it.
function More({ count, to }) {
  return count > ROWS ? <Link className="more-link" to={to}>{count - ROWS} more</Link> : null
}

// Next start time for each window, from the same planner the Usage page uses.
export function UsageWidget() {
  const [now, setNow] = useState(Date.now())
  const [ready, setReady] = useState(false)
  // Same refresh as the Usage page: picks up reports and saves made elsewhere.
  const refresh = () => kvRefresh(USAGE_KEY).then(() => setNow(Date.now())).finally(() => setReady(true))
  useEffect(() => { refresh() }, [])
  usePollWhenVisible(refresh, 30 * 1000)
  const saved = kvGet(USAGE_KEY, {})
  const active = { ...DEFAULT.active, ...saved.active }
  return (
    <Widget name="Usage" to="/usage">
      {!ready && <Loading label="usage" />}
      {ready && WINDOWS.map((win) => {
        const a = analyse(win, { ...DEFAULT[win.key], ...saved[win.key] }, now, active)
        const set = a && !a.tooFar && !a.noActive
        return (
          <div key={win.key} className="usage-short">
            <div className="flex-between gap-8">
              <span>{win.label}</span>
              {set
                ? <strong title={`Start using next. Reset in ${hm(a.left)}.`}>{a.now ? 'Use now' : `From ${fmt(a.resumeAt, now)}`}</strong>
                : <span className="text-secondary">{a?.noActive ? 'No active hours' : 'Not set'}</span>}
            </div>
            {set && <UsageBar used={a.used} pace={a.elapsedPct} tone={a.status.tone} />}
            {set && <div className={`usage-status ${a.status.tone}`}>{a.status.text}</div>}
          </div>
        )
      })}
    </Widget>
  )
}

// The site's day in one line, ticking like the one above it.
function SiteLine({ day }) {
  const [now, setNow] = useState(Date.now)
  useEffect(() => {
    const id = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(id)
  }, [])
  return (
    <div className="flex-between gap-8">
      <span>{STATUS[day.status]?.label ?? 'Unknown'}</span>
      <span className="num">{hms(totals(day, Math.max(now, day.since)).work)}</span>
    </div>
  )
}

// Today: Smoke's own day with its buttons, and what the Time Tracker site says.
export function TimeWidget() {
  const { day, error } = useSiteDay()
  return (
    <Widget name="Time" to="/timetracker">
      <SmokeDay />
      <div className="panel-group">Time Tracker site</div>
      {!day && !error && <Loading label="time tracker site" />}
      {error && <div className={day ? 'text-warning' : 'text-secondary'}>{error}</div>}
      {day && <SiteLine day={day} />}
    </Widget>
  )
}

// Open todos, the next due first. Ticking one marks it done, the same save the Todos page makes.
export function TodosWidget() {
  const toast = useToast()
  const [list, setList] = useState(loadTodos)
  const [text, setText] = useState('')
  const [saving, setSaving] = useState(false)
  useEffect(() => {
    const r = () => setList(loadTodos())
    window.addEventListener(TODOS_EVENT, r)
    return () => window.removeEventListener(TODOS_EVENT, r)
  }, [])
  const mutate = (change) => {
    setSaving(true)
    return mutateTodos(change)
      .catch((e) => toast(`Todo not saved: ${e.message}`, 'error'))
      .finally(() => setSaving(false))
  }
  const toggle = (t) => mutate((all) => all.map((x) => (x.id === t.id ? { ...x, done: true } : x)))
  const add = () => {
    if (!text.trim() || saving) return
    const item = newTodo(text)
    setText('')
    mutate((all) => [...all, item])
  }
  const open = list.filter((t) => !t.done).sort(byDue)
  return (
    <Widget name="Todos" count={open.length} to="/todos">
      <input placeholder="New todo" aria-label="New todo" value={text} onChange={(e) => setText(e.target.value)}
        onKeyDown={(e) => { if (e.key === 'Enter') add() }} />
      <div className="lines one">
        {open.slice(0, ROWS).map((t) => (
          <div key={t.id} className="line">
            <label className="todo-text">
              <input type="checkbox" checked={false} disabled={saving} onChange={() => toggle(t)} />
              <span>{t.text}</span>
            </label>
            {t.due && <span className={`line-note${isOverdue(t, Date.now()) ? ' text-danger' : ''}`}>{fmtDateTime(t.due)}</span>}
          </div>
        ))}
      </div>
      <More count={open.length} to="/todos" />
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
  const rows = [['Local', undefined], ['UTC', 'UTC'], ...kvGet('smoke.clocks.zones', []).slice(0, 5).map((z) => [z.replace(/_/g, ' '), z])]
  return (
    <Widget name="Clocks" to="/clocks">
      <div className="lines one">
        {rows.map(([name, zone]) => (
          <div key={name} className="line">
            <div className="row-text"><div>{name}</div></div>
            <span className="num">{time(zone)}</span>
          </div>
        ))}
      </div>
    </Widget>
  )
}

// The notes at the top of the Notes page: pinned first, then the last changed. A click opens the note there.
export function NotesWidget() {
  const navigate = useNavigate()
  const [notes, setNotes] = useState(null)
  const [error, setError] = useState('')
  const load = () => notesApi.list().then((r) => { setNotes(r.notes); setError('') }).catch((e) => setError(e.message))
  useEffect(() => { load() }, [])
  usePollWhenVisible(load, 60000)
  const top = (notes ?? [])
    .toSorted((a, b) => (b.pinned - a.pinned) || (b.updatedUtc > a.updatedUtc) - (b.updatedUtc < a.updatedUtc))
    .slice(0, ROWS)
  return (
    <Widget name="Notes" count={notes?.length} to="/notes"
      actions={<Link className="btn btn-ghost btn-icon btn-sm" to="/notes?open=new" title="New note" aria-label="New note"><Plus /></Link>}>
      {!notes && !error && <Loading label="notes" />}
      <ErrorText message={error} />
      {notes?.length === 0 && <div className="text-secondary">No notes yet.</div>}
      <div className="lines one">
        {top.map((n) => (
          <div key={n.id} className="line clickable" title={`Changed ${fmtUtc(n.updatedUtc)}`} {...clickable(() => navigate(`/notes?open=${encodeURIComponent(n.id)}`))}>
            <div className="row-text"><div>{n.title || n.body?.trim().split('\n')[0].slice(0, 80) || 'Untitled'}</div></div>
            {n.pinned && <Pin className="line-icon" aria-label="Pinned" />}
          </div>
        ))}
      </div>
      <More count={notes?.length ?? 0} to="/notes" />
    </Widget>
  )
}

// Snippets, copied with one click.
export function SnippetsWidget() {
  const list = kvGet('smoke.snippets', []).toSorted((a, b) => a.name.localeCompare(b.name))
  const copyText = useCopy()
  return (
    <Widget name="Snippets" count={list.length} to="/snippets">
      {list.length === 0 && <div className="text-secondary">No snippets yet.</div>}
      <div className="lines one">
        {list.slice(0, ROWS).map((s) => (
          <div key={s.id} className="line clickable" title={s.text} {...clickable(() => copyText(s.text, `"${s.name}"`))}>
            <div className="row-text"><div>{s.name}</div></div>
            <Copy className="row-hint" aria-hidden="true" />
          </div>
        ))}
      </div>
      <More count={list.length} to="/snippets" />
    </Widget>
  )
}
