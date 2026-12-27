import { createContext, memo, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import {
  RefreshCw, Play, Square, Save, BookmarkPlus, Trash2, HelpCircle,
  LogOut, Clock, CheckCircle2, ExternalLink, Columns3, Palette, Link2, MoreVertical,
  Pin, PinOff, History, ArrowUp, ArrowDown, Search, Copy, GitBranch,
} from 'lucide-react'
import { jiraApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import Dialog from '../components/Dialog.jsx'
import Loading from '../components/Loading.jsx'
import PagePending from '../components/PagePending.jsx'
import PageShell from '../components/PageShell.jsx'
import { formatDuration, formatAgo } from '../lib/duration.js'
import { useVisibilityRefresh } from '../lib/useVisibilityRefresh.js'
import { useAsyncEffect } from '../lib/useAsyncEffect.js'
import Field from '../components/Field.jsx'

const DEFAULT_JQL = 'Assignee = currentUser() AND status not in (Done, Closed, Cancelled)'

// A Jira page shown in a Multitask pane is an iframe with ?pane=<id>. Its column
// visibility and display variants are kept in this browser under that id, so changing
// them there leaves the main Jira page (and the server's settings) untouched.
const PANE_ID = new URLSearchParams(window.location.search).get('pane')
const PANE_KEY = PANE_ID ? `smoke.jira.pane.${PANE_ID}` : null
const EMPTY_SCOPE = { hidden: {}, views: {} }

function loadPaneScope() {
  if (!PANE_KEY) return null
  try { return { ...EMPTY_SCOPE, ...JSON.parse(localStorage.getItem(PANE_KEY)) } } catch { return { ...EMPTY_SCOPE } }
}

// Compact keeps only the working essentials; mirrors the server's compact preset.
const COMPACT_KEEP = new Set(['Timer', 'LogTime', 'Key', 'Summary', 'Status'])

export default function Jira() {
  const [state, setState] = useState(null)
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [busy, setBusy] = useState(false)
  const [querying, setQuerying] = useState(false)
  const [jql, setJql] = useState(DEFAULT_JQL)
  const [selectedQuery, setSelectedQuery] = useState('')
  const [helpOpen, setHelpOpen] = useState(false)
  const [columnsOpen, setColumnsOpen] = useState(false)
  const [paneScope, setPaneScope] = useState(loadPaneScope)
  useEffect(() => { if (PANE_KEY && paneScope) localStorage.setItem(PANE_KEY, JSON.stringify(paneScope)) }, [paneScope])
  const [colorsOpen, setColorsOpen] = useState(false)
  const [pastOpen, setPastOpen] = useState(false)
  const [saveQueryOpen, setSaveQueryOpen] = useState(false)
  // Jira's reason for rejecting the JQL last typed; the input keeps the text so it can be fixed.
  const [jqlError, setJqlError] = useState('')
  // Quick filter (browser only), sort, roving row focus and the auto-refresh interval.
  const [filter, setFilter] = useState('')
  const [sort, setSort] = useState(null) // { key, dir: 'asc' | 'desc' }; null keeps the JQL order
  const [focusId, setFocusId] = useState(null)
  const [autoMinutes, setAutoMinutes] = useState(() => Number(localStorage.getItem('jira.autoRefreshMinutes')) || 0)
  const filterRef = useRef(null)
  const stateRef = useRef(null)
  const busyRef = useRef(false)
  const refreshingRef = useRef(false)
  const [logTimeTask, setLogTimeTask] = useState(null)
  const [correctTimeTask, setCorrectTimeTask] = useState(null)
  // The open kebab menu: which task, and the viewport coordinates to render at.
  // Rendered in a portal so the scrolling, overflow-hidden table cannot clip it.
  const [menu, setMenu] = useState(null)
  const toast = useToast()
  const pollRef = useRef(null)

  // Login form state
  const [host, setHost] = useState('')
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')

  // Stable identity: functional updates read the previous value instead of
  // closing over `host`/`username`, so `apply` never changes and the mount
  // effect cannot re-run on every keystroke in the login form.
  // When the last server snapshot arrived. Elapsed timers are derived from
  // this instead of re-fetching the whole table every second.
  const receivedAtRef = useRef(Date.now())
  const [now, setNow] = useState(() => Date.now())

  // keepInput: a background refresh must not overwrite a query the user is typing or hide its error.
  const apply = useCallback((s, keepInput) => {
    if (!s) return
    receivedAtRef.current = Date.now()
    stateRef.current = s
    setState(s)
    if (!keepInput) {
      setJqlError('')
      setJql(s.jqlSearch ?? DEFAULT_JQL)
      setSelectedQuery(s.savedQueryName ?? '')
    }
    setHost((prev) => (s.host && !prev ? s.host : prev))
    setUsername((prev) => (s.username && !prev ? s.username : prev))
  }, [])

  // Arriving on the page should show fresh issues, not the snapshot left over
  // from the last visit, so a logged-in session also asks the server to
  // re-run the JQL before the table renders.
  useAsyncEffect(async (isLive) => {
    try {
      const s = await jiraApi.getState()
      if (!isLive()) return
      setLoadError('')
      apply(s)
      if (s?.loggedIn) {
        const fresh = await jiraApi.refresh()
        if (isLive()) apply(fresh)
      }
    } catch (e) {
      // Without a first answer it is unknown whether you are signed in, so the sign-in form must not appear.
      if (!isLive()) return
      if (stateRef.current) toast(e.message, 'error')
      else setLoadError(e.message)
    } finally {
      if (isLive()) setLoading(false)
    }
  }, [apply, toast, attempt])

  // Tick the elapsed time locally while any timer runs. This replaced a 1 Hz
  // getState() poll that rebuilt and re-sent every row once a second.
  // Include detached timers: when every running task has been filtered out of
  // the table, the tick still has to run or the pinned bar's clock freezes.
  const anyRunning = !!state?.tasks?.some((t) => t.isTimerRunning)
    || !!state?.detachedRunning?.some((t) => t.isTimerRunning)
  useEffect(() => {
    if (!anyRunning) return
    pollRef.current = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(pollRef.current)
  }, [anyRunning])

  useEffect(() => { busyRef.current = busy }, [busy])

  // Background re-query: never overlaps another refresh or a user action (the server
  // also refuses to run two at once) and keeps what the user is typing.
  const backgroundRefresh = useCallback(async () => {
    if (refreshingRef.current || busyRef.current) return
    refreshingRef.current = true
    try { apply(await jiraApi.refresh(), true) } catch { /* the next tick retries */ } finally { refreshingRef.current = false }
  }, [apply])

  // Whether the rows are older than the chosen interval (always false when auto-refresh is off).
  const isStale = useCallback(() => {
    if (!autoMinutes || !stateRef.current?.loggedIn) return false
    const last = stateRef.current.refreshTriedAtUtc ?? stateRef.current.refreshedAtUtc
    const at = last ? Date.parse(last) : 0
    return Date.now() - at >= autoMinutes * 60000
  }, [autoMinutes])

  // Reconcile with the server on focus/visibility; when data is older than the
  // interval this re-queries Jira instead of re-reading the cached snapshot.
  // The timer only re-queries when the rows are stale; it never re-reads the snapshot.
  useVisibilityRefresh(() => {
    if (isStale()) { backgroundRefresh(); return }
    jiraApi.getState().then((s) => apply(s)).catch(() => {})
  }, {
    ms: autoMinutes ? 15000 : 0,
    tick: () => { if (isStale()) backgroundRefresh() },
  })

  // Palette actions (refresh, run query, timer) change server state from outside this page.
  useEffect(() => {
    const onChanged = () => jiraApi.getState().then((s) => apply(s)).catch(() => {})
    window.addEventListener('jira-changed', onChanged)
    return () => window.removeEventListener('jira-changed', onChanged)
  }, [apply])

  // "/" focuses the quick filter unless the user is already typing somewhere.
  useEffect(() => {
    function onKey(e) {
      if (e.key !== '/' || e.ctrlKey || e.metaKey || e.altKey) return
      const el = e.target
      if (el?.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(el?.tagName)) return
      if (document.querySelector('.dialog-backdrop')) return
      if (!filterRef.current) return
      e.preventDefault()
      filterRef.current.focus()
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  // Esc closes the row menu (dialogs close themselves).
  useEffect(() => {
    if (!menu) return
    const onKey = (e) => { if (e.key === 'Escape') setMenu(null) }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [menu])

  // onError, when given, receives the message so it can also stay on screen (rejected JQL).
  async function run(fn, successMessage, onError) {
    if (busy) return
    setBusy(true)
    try {
      const s = await fn()
      if (s) apply(s)
      if (successMessage) toast(successMessage)
    } catch (e) {
      if (onError) onError(e.message)
      toast(e.message, 'error')
    } finally {
      setBusy(false)
    }
  }

  async function login(e) {
    e.preventDefault()
    await run(() => jiraApi.login(host, username, password), 'Logged in to Jira.')
    setPassword('')
  }

  async function runQuery() {
    // Re-running keeps the saved query selected when the JQL still matches it;
    // a hand-edited query disowns the selection so the dropdown reflects reality.
    const queries = state?.savedQueries ?? []
    const match = queries.find((q) => q.name === selectedQuery && q.jql === jql)
    setQuerying(true)
    try {
      await run(() => jiraApi.setJql(jql, match ? match.name : null), undefined, setJqlError)
    } finally {
      setQuerying(false)
    }
  }

  function pickQuery(name) {
    setSelectedQuery(name)
    const q = state.savedQueries.find((x) => x.name === name)
    if (!q) return
    setJql(q.jql)
    setQuerying(true)
    run(() => jiraApi.setJql(q.jql, q.name), undefined, setJqlError).finally(() => setQuerying(false))
  }

  async function deleteQuery() {
    if (!selectedQuery) return
    await run(() => jiraApi.deleteQuery(selectedQuery))
    setSelectedQuery('')
  }

  async function toggleTimer(taskId) {
    await run(() => jiraApi.toggleTimer(taskId))
  }

  // Pinning only reorders rows; the server stores the ids so the order
  // survives a restart and a query change.
  async function togglePinned(task) {
    await run(() => jiraApi.setPinned(task.id, !task.pinned))
  }

  async function submitLogTime(description, minutes) {
    const task = logTimeTask
    setLogTimeTask(null)
    if (!task) return
    setBusy(true)
    try {
      const r = await jiraApi.logTime(task.id, description, minutes)
      if (r.state) apply(r.state)
      toast(r.message)
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setBusy(false)
    }
  }

  async function toggleColumn(key, visible) {
    if (paneScope) return setPaneScope((s) => ({ ...s, hidden: { ...s.hidden, [key]: !visible } }))
    await run(() => jiraApi.setColumn(key, visible))
  }

  // Pane presets work on this pane only. "Reset" drops the pane's own choices so it follows the main page again.
  function applyPanePreset(preset) {
    setPaneScope((s) => {
      if (preset === 'default') return { ...s, hidden: {}, views: {} }
      const hidden = { ...s.hidden }
      for (const c of state.columns) {
        if (c.custom) { if (preset === 'compact') hidden[c.key] = true }
        else hidden[c.key] = preset === 'compact' ? !COMPACT_KEEP.has(c.key) : false
      }
      return { ...s, hidden }
    })
  }

  // Copies the ticket URL. clipboard.writeText needs a secure context; a bare
  // http://host page falls back to the legacy copy path, which still works.
  async function copyLink(url, what = 'Link') {
    if (!url) return
    try {
      if (navigator.clipboard?.writeText) {
        await navigator.clipboard.writeText(url)
      } else {
        const ta = document.createElement('textarea')
        ta.value = url
        ta.style.position = 'fixed'
        ta.style.opacity = '0'
        document.body.appendChild(ta)
        ta.select()
        document.execCommand('copy')
        document.body.removeChild(ta)
      }
      toast(`${what} copied.`)
    } catch {
      toast(`Could not copy the ${what.toLowerCase()}.`, 'error')
    }
  }

  // Anchors the menu under the button, right-aligned. Rendering it in a portal
  // keeps it out of the table's overflow clip, which was cutting it off.
  function openMenu(e, task) {
    if (menu?.taskId === task.id) {
      setMenu(null)
      return
    }
    const r = e.currentTarget.getBoundingClientRect()
    setMenu({ taskId: task.id, task, top: r.bottom + 4, right: window.innerWidth - r.right })
  }

  async function submitCorrectTime(seconds) {
    const task = correctTimeTask
    setCorrectTimeTask(null)
    if (!task) return
    setBusy(true)
    try {
      // /api/jira/timer/correct returns the state itself (unlike /logtime,
      // which wraps it in { message, state }), so apply the response directly.
      const r = await jiraApi.correctTime(task.id, seconds)
      if (r) apply(r)
      toast(`Set tracked time on ${task.key} to ${formatDuration(seconds)}.`)
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setBusy(false)
    }
  }

  async function setColor(kind, name, color) {
    await run(() => jiraApi.setColor(kind, name, color))
  }

  // The chosen variant is persisted server-side so it survives a restart.
  async function cycleColumn(key, count) {
    const next = ((columnViews[key] ?? 0) + 1) % count
    if (paneScope) return setPaneScope((s) => ({ ...s, views: { ...s.views, [key]: next } }))
    await run(() => jiraApi.setColumnView(key, next))
  }

  // These hooks must run on every render, including the logged-out and
  // loading ones, so they sit above the early returns. Their bodies already
  // tolerate a null `state`.
  const drift = state ? Math.max(0, Math.floor((now - receivedAtRef.current) / 1000)) : 0

  const totals = useMemo(() => {
    // Detached timers count too, or the header total stops advancing when the
    // only running task is filtered out of the table.
    const running = state?.tasks?.some((t) => t.isTimerRunning)
      || state?.detachedRunning?.some((t) => t.isTimerRunning)
    const extra = running ? drift : 0
    return {
      elapsed: state?.todayTotalElapsedSeconds != null
        ? formatDuration(state.todayTotalElapsedSeconds + extra)
        : (state?.todayTotalElapsed ?? ''),
      logged: state?.todayTotalLoggedSeconds != null
        ? formatDuration(state.todayTotalLoggedSeconds)
        : (state?.todayTotalLogged ?? ''),
    }
  }, [state, drift])

  // Rows hold server values only; the 1 s drift is applied by liveRow() in the cells that show it,
  // so the row objects stay the same between ticks and their memoized rows are not re-rendered.
  const tasks = useMemo(() => {
    const list = state?.tasks ?? []
    const pinned = state?.pinnedTaskIds ?? []
    const rows = list.map((t) => ({ ...t, pinned: pinned.includes(t.id) }))

    // Pinned tickets sink to the bottom in the order they were pinned, so the
    // JQL's own ORDER BY keeps deciding the rest of the list.
    const rank = (t) => {
      const i = pinned.indexOf(t.id)
      return i < 0 ? -1 : i
    }
    return rows.sort((a, b) => {
      const ra = rank(a)
      const rb = rank(b)
      if (ra < 0 && rb < 0) return 0
      if (ra < 0) return -1
      if (rb < 0) return 1
      return ra - rb
    })
  }, [state])

  // Running tasks that dropped out of the current filter, ticking like rows do.
  const detached = useMemo(() => {
    return (state?.detachedRunning ?? []).map((t) => ({
      ...t,
      timedSeconds: t.timedSeconds + drift,
    }))
  }, [state, drift])

  // Quick filter and sort happen in the browser. Pinned rows always stay at the bottom,
  // in pin order, whatever the sort.
  const rows = useMemo(() => {
    const q = filter.trim().toLowerCase()
    let list = tasks
    if (q) {
      list = list.filter((t) => [t.key, t.summary, t.status, t.assignee]
        .some((v) => (v ?? '').toLowerCase().includes(q)))
    }
    const top = list.filter((t) => !t.pinned)
    const bottom = list.filter((t) => t.pinned)
    if (sort) {
      const dir = sort.dir === 'desc' ? -1 : 1
      top.sort((a, b) => dir * compareValues(sortValue(liveRow(a, drift), sort.key), sortValue(liveRow(b, drift), sort.key)))
    }
    return [...top, ...bottom]
  }, [tasks, filter, sort, drift])

  // Column lists are memoized so the memoized rows see the same props between ticks.
  const columnViews = useMemo(
    () => (paneScope ? { ...(state?.columnViews ?? {}), ...paneScope.views } : (state?.columnViews ?? {})),
    [state, paneScope],
  )
  const visibleColumns = useMemo(
    () => (state?.columns ?? [])
      .filter((c) => (paneScope && c.key in paneScope.hidden ? !paneScope.hidden[c.key] : c.visible))
      .map((c) => c.key),
    [state, paneScope],
  )
  // Schema type per column, used to pick a renderer and a cycle length.
  const typeByKey = useMemo(() => Object.fromEntries((state?.columns ?? []).map((c) => [c.key, c.type])), [state])

  // Row handlers read the latest closures through a ref, so JiraRow keeps a stable identity.
  const rowHandlers = useRef(null)
  useEffect(() => { rowHandlers.current = { toggleTimer, copyLink, openMenu, onRowKey } })
  const rowActions = useMemo(() => ({
    toggleTimer: (id) => rowHandlers.current.toggleTimer(id),
    copyLink: (url) => rowHandlers.current.copyLink(url),
    openMenu: (e, t) => rowHandlers.current.openMenu(e, t),
    onRowKey: (e, t) => rowHandlers.current.onRowKey(e, t),
  }), [])

  if (loading || loadError) return <PagePending title="Jira" label="Jira" error={loadError} onRetry={() => { setLoadError(''); setLoading(true); setAttempt((n) => n + 1) }} />

  if (!state?.loggedIn) {
    return (
      <PageShell title="Jira" subtitle="Sign in to browse and track your Jira issues.">
        {state?.sessionLost && (
          <div className="section"><div className="jira-error" role="alert">{state.refreshError || 'Jira rejected your credentials. Log in again to reconnect.'}</div></div>
        )}
        <div className="form-section" style={{ maxWidth: 460 }}>
          <form onSubmit={login}>
            <Field label="Host">
              <input value={host} onChange={(e) => setHost(e.target.value)} placeholder="https://jira.example.com" autoComplete="off" />
            </Field>
            <Field label="Username">
              <input value={username} onChange={(e) => setUsername(e.target.value)} autoComplete="username" />
            </Field>
            <Field label="Password" hint="Stored encrypted with Windows DPAPI, not in plaintext.">
              <input type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="current-password" />
            </Field>
            <button className="btn btn-primary" disabled={busy}>Login</button>
          </form>
        </div>
      </PageShell>
    )
  }

  const isColumnVisible = (c) => (paneScope && c.key in paneScope.hidden ? !paneScope.hidden[c.key] : c.visible)
  const headerByKey = Object.fromEntries(state.columns.map((c) => [c.key, c.header]))
  // The row that holds focus, or the first row when none does; computed once, not per row.
  const focusTarget = rows.some((r) => r.id === focusId) ? focusId : rows[0]?.id

  // Built-in columns declare a fixed cycle; a custom field's cycle comes from its
  // schema type, so a user picker rotates through name formats like Assignee.
  // asc, then desc, then back to the JQL order.
  function clickSort(key) {
    setSort((cur) => {
      if (!cur || cur.key !== key) return { key, dir: 'asc' }
      return cur.dir === 'asc' ? { key, dir: 'desc' } : null
    })
  }

  // Roving focus: one row is tabbable; arrows move it, Enter/Space start or stop its timer.
  function onRowKey(e, t) {
    if (e.target !== e.currentTarget) return
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault()
      const next = e.key === 'ArrowDown' ? e.currentTarget.nextElementSibling : e.currentTarget.previousElementSibling
      if (next?.dataset?.id) { setFocusId(next.dataset.id); next.focus() }
    } else if (e.key === 'Enter' || e.key === ' ') {
      e.preventDefault()
      toggleTimer(t.id)
    }
  }

  const cycleCountFor = (key) => {
    if (VIEW_COUNTS[key]) return VIEW_COUNTS[key]
    const type = typeByKey[key]
    if (type === 'user' || type === 'userarray') return 8
    if (type === 'date' || type === 'datetime') return 2
    return 0
  }

  // Pinned tickets live in the fixed bar at the bottom, not in the grid, so they
  // stay visible no matter where the table is scrolled. The server sends them
  // separately, so they are shown even when the current JQL no longer returns them.
  const pinnedTickets = (state?.pinnedTasks ?? []).map((t) => {
    const rest = { ...t, pinned: true }
    if (!t.isTimerRunning) return rest
    const timedSeconds = t.timedSeconds + drift
    return { ...rest, timedSeconds, timedLabel: formatDuration(timedSeconds) }
  })

  return (
    // When a pinned bar is shown it needs room, or it covers the last rows.
    <PageShell
      title="Jira"
      subtitle={state.jiraUser ? `Signed in as ${state.jiraUser}` : 'Signed in'}
      actions={
          <>
            <span className="text-secondary" title="Total time tracked today across all tasks">
              <Clock /> {totals.elapsed}
            </span>
            <span className="text-secondary" title="Total logged in Jira today, summed across the tasks currently shown">
              <CheckCircle2 /> {totals.logged}
            </span>
            <button className="btn btn-secondary btn-icon" onClick={() => run(() => jiraApi.refresh())} disabled={busy} title="Refresh"><RefreshCw /></button>
            <button className="btn btn-ghost btn-icon" onClick={() => setPastOpen(true)} title="Past days: view and correct tracked time"><History /></button>
            <button className="btn btn-ghost btn-icon" onClick={() => run(() => jiraApi.logout())} title="Logout"><LogOut /></button>
          </>
        }
    >
    <div className={(pinnedTickets.length > 0 || detached.length > 0) ? 'jira-page-pinned' : undefined}>
      <div className="section">
        <div className="flex gap-8 items-center jira-toolbar">
          <JqlInput value={jql} onChange={setJql} onSubmit={runQuery} />
          <button className="btn btn-secondary btn-icon" onClick={runQuery} disabled={busy} title="Run query"><RefreshCw /></button>
          <button className="btn btn-ghost btn-icon" onClick={() => setHelpOpen(true)} title="Query syntax help"><HelpCircle /></button>
          <button className="btn btn-ghost btn-icon" onClick={() => setSaveQueryOpen(true)} title="Save current query"><BookmarkPlus /></button>
          <select value={selectedQuery} onChange={(e) => pickQuery(e.target.value)} title="Saved queries" style={{ width: 160 }}>
            <option value="">Saved queries…</option>
            {state.savedQueries.map((q) => <option key={q.name} value={q.name}>{q.name}</option>)}
          </select>
          <button className="btn btn-ghost btn-icon" onClick={deleteQuery} disabled={!selectedQuery || busy} title="Delete selected saved query"><Trash2 /></button>
          <select value={autoMinutes} title="Auto-refresh while this page is visible" style={{ width: 130 }}
                  onChange={(e) => { const m = Number(e.target.value); setAutoMinutes(m); localStorage.setItem('jira.autoRefreshMinutes', String(m)) }}>
            <option value={0}>Auto-refresh: off</option>
            <option value={5}>Every 5 min</option>
            <option value={15}>Every 15 min</option>
          </select>
          <button className="btn btn-ghost btn-icon" onClick={() => setColumnsOpen(true)} title="Choose columns"><Columns3 /></button>
          <button className="btn btn-ghost btn-icon" onClick={() => setColorsOpen(true)} title="Status and priority colours"><Palette /></button>
        </div>
      </div>

      {(jqlError || state.refreshError) && (
        <div className="section" style={{ paddingTop: 0, borderTop: 'none' }}>
          <div className="jira-error" role="alert">
            {jqlError
              ? `Jira rejected this query: ${jqlError} The table still shows the results of the last query that worked (${state.jqlSearch}).`
              : state.refreshErrorKind === 'jql'
                ? `Jira rejected the current query: ${state.refreshError} Rows below may be out of date.`
                : `${state.refreshError} Rows below may be out of date.`}
          </div>
        </div>
      )}

      <div className="section" style={{ paddingTop: 0, borderTop: 'none' }}>
        <div className="flex gap-8 items-center" style={{ marginBottom: 8 }}>
          <Search size={14} />
          <input ref={filterRef} value={filter} placeholder="Filter rows (press / to focus, Esc clears)"
                 style={{ flex: 1 }} autoComplete="off" spellCheck={false}
                 onChange={(e) => setFilter(e.target.value)}
                 onKeyDown={(e) => { if (e.key === 'Escape') { if (filter) setFilter(''); else e.currentTarget.blur() } }} />
          {filter && <span className="text-secondary">{rows.length} of {tasks.length}</span>}
        </div>
        {querying && <Loading label="results" className="mt-8" />}
        <div className="jira-scroll">
          <DriftContext.Provider value={drift}>
          <table>
            {/* Headerless leading column holds each row's start/stop button,
                so the time values to its right line up. Columns size to
                their content; only the timing cells are pinned. */}
            <colgroup>
              <col className="jira-col-TimerAction" />
              {visibleColumns.map((key) => (
                <col key={key} className={`jira-col-${key}`} />
              ))}
              <col className="jira-col-Copy" />
            </colgroup>
            <thead>
              <tr>
                <th className="jira-col-TimerAction" />
                {visibleColumns.map((key) => {
                  const cycle = cycleCountFor(key)
                  const active = sort?.key === key
                  return (
                    <th
                      key={key}
                      className={`jira-col-${key} jira-th-sort`}
                      aria-sort={active ? (sort.dir === 'asc' ? 'ascending' : 'descending') : 'none'}
                      onClick={(e) => (e.shiftKey && cycle ? cycleColumn(key, cycle) : clickSort(key))}
                      title={cycle ? 'Click to sort; Shift-click or the arrows button changes how it is displayed' : 'Click to sort'}
                    >
                      {headerByKey[key]}
                      {active && (sort.dir === 'asc' ? <ArrowUp size={12} /> : <ArrowDown size={12} />)}
                      {cycle ? (
                        <button type="button" className="jira-th-cycle-btn" title="Change how this column is displayed"
                                onClick={(e) => { e.stopPropagation(); cycleColumn(key, cycle) }}>{'\u21C4'}</button>
                      ) : null}
                    </th>
                  )
                })}
                <th className="jira-col-Copy" />
              </tr>
            </thead>
            <tbody>
              {rows.map((t) => (
                <JiraRow key={t.id} t={t} visibleColumns={visibleColumns} columnViews={columnViews} typeByKey={typeByKey}
                         statusColors={state.statusColors} priorityColors={state.priorityColors} busy={busy}
                         tabbable={t.id === focusTarget} actions={rowActions} setFocusId={setFocusId} setLogTimeTask={setLogTimeTask} />
              ))}
              {rows.length === 0 && (
                <tr><td colSpan={visibleColumns.length + 2}>
                  <span className="text-secondary">{tasks.length > 0 ? 'No rows match the filter.' : 'No issues. Adjust the JQL and refresh.'}</span>
                </td></tr>
              )}
            </tbody>
          </table>
          </DriftContext.Provider>
        </div>
      </div>

      {(pinnedTickets.length > 0 || detached.length > 0) && (
        <div className="jira-pinned-running">
          {pinnedTickets.map((t) => (
            <div key={`pin-${t.id}`} className="jira-pinned-row">
              <Pin className="jira-pinned-icon" />
              <a href={t.issuePageUrl} target="_blank" rel="noreferrer" className="jira-key">
                {t.key}
              </a>
              <span className="jira-pinned-summary" title={t.summary}>{t.summary}</span>
              {t.isTimerRunning && (
                <span className="jira-num jira-pinned-time">{t.timedLabel}</span>
              )}
              {t.isTimerRunning && (
                <button className="btn btn-ghost btn-icon btn-sm" disabled={busy}
                        onClick={() => toggleTimer(t.id)} title="Stop">
                  <Square />
                </button>
              )}
              <button className="btn btn-ghost btn-icon btn-sm" disabled={busy}
                      onClick={() => togglePinned(t)} title="Unpin ticket">
                <PinOff />
              </button>
            </div>
          ))}
          {detached.map((t) => (
            <div key={t.id} className="jira-pinned-row">
              <Play className="jira-pinned-icon" />
              <a href={t.issuePageUrl} target="_blank" rel="noreferrer" className="jira-key">
                {t.key}
              </a>
              <span className="jira-pinned-summary" title={t.summary}>{t.summary}</span>
              <span className="jira-num jira-pinned-time">{formatDuration(t.timedSeconds)}</span>
              <button className="btn btn-ghost btn-icon btn-sm" disabled={busy}
                      onClick={() => toggleTimer(t.id)} title="Stop">
                <Square />
              </button>
            </div>
          ))}
        </div>
      )}

      {helpOpen && (
        <Dialog title="Query syntax" onClose={() => setHelpOpen(false)}>
          <pre className="jql-help">{`Fields:  project, assignee, reporter, status, priority, created, updated, summary, text

Operators:  =  !=  >  >=  <  <=  ~ (contains)  in (...)  not in (...)  is / is not

Functions:  currentUser()  now()  startOfDay()  startOfWeek()

Combine with AND / OR / NOT, and sort with ORDER BY <field> ASC|DESC.

Examples:
  assignee = currentUser() AND status != Done
  project = ABC AND created >= -7d ORDER BY created DESC
  text ~ "login bug"`}</pre>
        </Dialog>
      )}

      {columnsOpen && (
        <ColumnsDialog columns={state.columns.map((c) => ({ ...c, visible: isColumnVisible(c) }))} busy={busy}
                       onClose={() => setColumnsOpen(false)}
                       onToggle={toggleColumn}
                       onPreset={(p) => (paneScope ? applyPanePreset(p) : run(() => jiraApi.setColumnPreset(p)))} />
      )}

      {pastOpen && (
        <PastDaysDialog days={state.pastDays ?? []} busy={busy} onClose={() => setPastOpen(false)}
                        onSave={(date, taskId, seconds) => run(() => jiraApi.correctDay(date, taskId, seconds), 'Saved.')} />
      )}

      {colorsOpen && (
        <ColorsDialog
          statusColors={state.statusColors}
          priorityColors={state.priorityColors}
          busy={busy}
          onClose={() => setColorsOpen(false)}
          onChange={setColor}
        />
      )}

      {saveQueryOpen && (
        <SaveQueryDialog
          initialName={selectedQuery}
          onCancel={() => setSaveQueryOpen(false)}
          onSave={async (name) => {
            setSaveQueryOpen(false)
            await run(() => jiraApi.saveQuery(name, jql), 'Query saved.')
            // Saving under a name also selects it, so the choice survives a restart.
            await run(() => jiraApi.setJql(jql, name))
            setSelectedQuery(name)
          }}
        />
      )}

      {logTimeTask && (
        <LogTimeDialog
          task={liveRow(logTimeTask, drift)}
          onCancel={() => setLogTimeTask(null)}
          onLog={submitLogTime}
        />
      )}

      {menu && createPortal(
        <>
          {/* Invisible full-screen catcher closes the menu on any outside click. */}
          <div className="jira-menu-backdrop" onClick={() => setMenu(null)} />
          <div className="jira-menu" role="menu"
               style={{ position: 'fixed', top: menu.top, right: menu.right }}>
            <button className="jira-menu-item" role="menuitem"
                    onClick={() => { const task = menu.task; setMenu(null); togglePinned(task) }}>
              {menu.task.pinned ? <PinOff /> : <Pin />}
              {menu.task.pinned ? 'Unpin ticket' : 'Pin to bottom'}
            </button>
            <button className="jira-menu-item" role="menuitem"
                    onClick={() => { const task = menu.task; setMenu(null); copyLink(task.issuePageUrl) }}>
              <Link2 /> Copy link
            </button>
            <button className="jira-menu-item" role="menuitem"
                    onClick={() => { const task = menu.task; setMenu(null); copyLink(task.key, 'Key') }}>
              <Copy /> Copy key
            </button>
            <button className="jira-menu-item" role="menuitem"
                    onClick={() => { const task = menu.task; setMenu(null); copyLink(branchName(task), 'Branch name') }}>
              <GitBranch /> Copy branch name
            </button>
            <button className="jira-menu-item" role="menuitem"
                    onClick={() => { const task = menu.task; setMenu(null); setCorrectTimeTask(task) }}>
              <Clock /> Correct time
            </button>
          </div>
        </>,
        document.body,
      )}

      {correctTimeTask && (
        <CorrectTimeDialog
          task={liveRow(correctTimeTask, drift)}
          busy={busy}
          onCancel={() => setCorrectTimeTask(null)}
          onSave={submitCorrectTime}
        />
      )}
    </div>
    </PageShell>
  )
}

// The JQL vocabulary, grouped by what a caret position can expect. It is
// static and offline: no Jira round-trip per keystroke, same list for everyone.
// Field names are lowercase because JQL is case-sensitive for them.
const JQL_FIELDS = [
  'project', 'assignee', 'reporter', 'creator', 'status', 'priority', 'summary', 'text',
  'description', 'comment', 'environment', 'labels', 'issuetype', 'resolution',
  'created', 'updated', 'resolved', 'duedate', 'resolutiondate', 'lastViewed',
  'component', 'components', 'fixversion', 'fixversions', 'affectedversion', 'versions',
  'watcher', 'voter', 'votes', 'watches', 'attachments', 'subtasks', 'parent', 'key',
  'timespent', 'timeestimate', 'timeoriginalestimate', 'remainingEstimate',
  'originalEstimate', 'worklogauthor', 'worklogdate', 'sprint', 'epic link',
]

const JQL_OPERATORS = [
  '=', '!=', '>', '>=', '<', '<=', '~', '!~',
  'in', 'not in', 'is', 'is not', 'changed',
  'AND', 'OR', 'NOT', 'ORDER BY', 'ASC', 'DESC',
]

const JQL_FUNCTIONS = [
  'currentUser()', 'now()', 'startOfDay()', 'endOfDay()', 'startOfWeek()', 'endOfWeek()',
  'startOfMonth()', 'endOfMonth()', 'startOfYear()', 'endOfYear()',
  'openSprints()', 'closedSprints()', 'futureSprints()',
  'releasedVersions()', 'unreleasedVersions()', 'latestReleasedVersion()',
  'membersOf()', 'linkedIssues()', 'votedIssues()', 'watchedIssues()',
  'projectsLeadByUser()', 'issuesWithRemoteLinks()',
]

const JQL_VALUES = [
  'Done', 'Closed', 'Cancelled', 'In Progress', 'To Do', 'Open', 'Reopened', 'In Review',
  'Blocked', 'Resolved',
  'Highest', 'High', 'Medium', 'Low', 'Lowest', 'Blocker', 'Critical', 'Major', 'Minor',
  'Trivial', 'Bug', 'Task', 'Story', 'Epic', 'Sub-task', 'Improvement', 'New Feature',
  'Fixed', "Won't Fix", 'Duplicate', 'Incomplete', 'Cannot Reproduce', 'Unresolved',
]

// Flat (word, group) list, built once so ranking never re-scans the groups.
const JQL_VOCAB = [
  ...JQL_FIELDS.map((w) => ({ w, group: 'field' })),
  ...JQL_OPERATORS.map((w) => ({ w, group: 'operator' })),
  ...JQL_FUNCTIONS.map((w) => ({ w, group: 'function' })),
  ...JQL_VALUES.map((w) => ({ w, group: 'value' })),
]

const JQL_FIELD_WORDS = new Set(JQL_FIELDS.map((w) => w.toLowerCase()))

// What the next word should be, judged by the last complete token. The groups
// are offered in this order: after a field comes an operator, after an
// operator a value or function, after AND/OR/NOT a field again.
function expectedGroups(text) {
  const tokens = text.trim().split(/\s+/).filter(Boolean)
  // A trailing "(" or "," still belongs to the previous token's clause:
  // "status in (" expects values, "AND (" expects fields.
  let i = tokens.length - 1
  while (i >= 0 && /^[(,]+$/.test(tokens[i])) i -= 1
  const last = i >= 0 ? tokens[i].toLowerCase() : ''
  if (!last) return ['field', 'operator']
  if (last === 'and' || last === 'or' || last === 'not') return ['field', 'function']
  if (last === 'by') return ['field']
  if (JQL_FIELD_WORDS.has(last)) return ['operator']
  if (last === 'in' || last === 'is' || last === 'changed' || /[=<>~]$/.test(last)) {
    return ['value', 'function']
  }
  return ['field', 'value', 'operator', 'function']
}

// Ranked suggestions for the caret: the word being typed is matched by prefix,
// and from three characters also by substring ("gress" finds "In Progress").
// Words from an expected group sort ahead of the rest.
function completeJql(before, prefix) {
  const lower = prefix.toLowerCase()
  const expected = new Set(expectedGroups(before.slice(0, before.length - prefix.length)))
  const scored = []
  for (const { w, group } of JQL_VOCAB) {
    const wl = w.toLowerCase()
    if (!lower) {
      if (expected.has(group)) scored.push({ w, group, score: 0 })
      continue
    }
    if (wl === lower) continue
    const starts = wl.startsWith(lower)
    if (!starts && !(lower.length >= 3 && wl.includes(lower))) continue
    scored.push({ w, group, score: (expected.has(group) ? 0 : 2) + (starts ? 0 : 1) })
  }
  scored.sort((a, b) => a.score - b.score)
  const seen = new Set()
  const out = []
  for (const { w, group } of scored) {
    if (seen.has(w)) continue
    seen.add(w)
    out.push({ word: w, insert: jqlInsert(w, group) })
    if (out.length >= 10) break
  }
  return out
}

// What actually gets typed for a suggestion. JQL wants quotes around
// multi-word field names and values but not around multi-word operators such
// as "not in" or "ORDER BY", so only those stay bare.
function jqlInsert(word, group) {
  if (group === 'operator' || !/\s/.test(word)) return word
  return `"${word}"`
}

// The part of the query a suggestion would replace: the longest tail of the
// text before the caret that could still grow into a vocabulary word. Matching
// the vocabulary instead of splitting on spaces is what lets "In Pro" complete
// to "In Progress" as one unit, and stopping at the longest such tail keeps
// the words before it intact. After whitespace or a bracket the caret starts a
// fresh word, and text that can never match is returned whole, so accepting a
// suggestion always replaces exactly the word the caret is in.
function currentPrefix(before) {
  if (!before || /[\s(,]$/.test(before)) return ''
  const lower = before.toLowerCase()
  const boundary = (start) => start === 0 || /[\s(,]/.test(lower[start - 1])
  let len = 0
  for (const { w } of JQL_VOCAB) {
    const wl = w.toLowerCase()
    for (let n = Math.min(wl.length, lower.length); n > len; n -= 1) {
      if (!boundary(lower.length - n)) continue
      if (wl.startsWith(lower.slice(-n))) { len = n; break }
    }
  }
  if (len > 0) return before.slice(before.length - len)
  return before.match(/[A-Za-z0-9_]+$/)?.[0] ?? ''
}

// JQL box with inline suggestions. Only the word at the caret is matched, so
// editing mid-query behaves the same as typing at the end. The list is
// context-aware: after a field it offers operators, after an operator values
// and functions, and a blank word at a clause start lists the fields.
// Up/Down move, Tab always accepts, Enter accepts only while a word is being
// typed so it can still run the query, Escape dismisses.
function JqlInput({ value, onChange, onSubmit }) {
  const inputRef = useRef(null)
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(0)
  const [caret, setCaret] = useState(0)

  const before = value.slice(0, caret)
  const prefix = currentPrefix(before)

  const suggestions = useMemo(() => {
    if (!open) return []
    return completeJql(before, prefix)
  }, [open, before, prefix])

  function accept(suggestion) {
    if (!suggestion) return
    const start = caret - prefix.length
    const rest = value.slice(caret)
    // Follow a finished word with a space so the next list (operators after a
    // field, say) appears without another keystroke.
    const tail = rest === '' || !/^[\s),]/.test(rest) ? ' ' : ''
    const next = value.slice(0, start) + suggestion.insert + tail + rest
    onChange(next)
    const pos = start + suggestion.insert.length + tail.length
    setCaret(pos)
    setActive(0)
    // Keep the list open so the follow-up suggestions are one keystroke away.
    setOpen(tail !== '')
    // React paints the new value asynchronously; move the caret afterwards.
    requestAnimationFrame(() => {
      const el = inputRef.current
      if (el) { el.focus(); el.setSelectionRange(pos, pos) }
    })
  }

  function handleChange(e) {
    onChange(e.target.value)
    setCaret(e.target.selectionStart ?? e.target.value.length)
    setOpen(true)
    setActive(0)
  }

  function handleKeyDown(e) {
    const has = open && suggestions.length > 0
    if (has && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) {
      e.preventDefault()
      const step = e.key === 'ArrowDown' ? 1 : -1
      setActive((i) => (i + step + suggestions.length) % suggestions.length)
      return
    }
    if (has && e.key === 'Tab') {
      e.preventDefault()
      accept(suggestions[Math.min(active, suggestions.length - 1)])
      return
    }
    // Enter accepts only while a word is being typed; on an empty word it
    // means "run the query", which is what the user asked for by pressing it.
    if (has && e.key === 'Enter' && prefix) {
      e.preventDefault()
      accept(suggestions[Math.min(active, suggestions.length - 1)])
      return
    }
    if (e.key === 'Escape') {
      setOpen(false)
      return
    }
    if (e.key === 'Enter') {
      setOpen(false)
      onSubmit()
    }
  }

  return (
    <div className="jql-input">
      <input
        ref={inputRef}
        value={value}
        onChange={handleChange}
        onKeyDown={handleKeyDown}
        onKeyUp={(e) => setCaret(e.currentTarget.selectionStart ?? 0)}
        onClick={(e) => setCaret(e.currentTarget.selectionStart ?? 0)}
        onBlur={() => setOpen(false)}
        placeholder="JQL query"
        autoComplete="off"
        spellCheck={false}
      />
      {open && suggestions.length > 0 && (
        <ul className="jql-suggest" role="listbox">
          {suggestions.map((s, i) => (
            <li
              key={s.word}
              role="option"
              aria-selected={i === active}
              className={i === active ? 'active' : undefined}
              onMouseDown={(e) => { e.preventDefault(); accept(s) }}
            >
              {s.word}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

// How many display variants each cycling column offers. Clicking a header
// advances to the next one, wrapping at the end.
const VIEW_COUNTS = {
  Created: 2,      // absolute date <-> relative age
  Updated: 2,      // same treatment as Created
  Assignee: 8,     // six text formats, then avatar, then avatar + first name
  Creator: 8,
  Reporter: 8,
}

const isPersonColumn = (col) => col === 'Assignee' || col === 'Creator' || col === 'Reporter'

// Same parts Date#toLocaleString() uses by default, built once instead of per cell.
const localeDateFormat = new Intl.DateTimeFormat(undefined, {
  year: 'numeric', month: 'numeric', day: 'numeric', hour: 'numeric', minute: 'numeric', second: 'numeric',
})

// Same text as Date#toLocaleString() for a Date.
const localeDate = (d) => (Number.isNaN(d.getTime()) ? 'Invalid Date' : localeDateFormat.format(d))

// A blank date means Jira had no value; render nothing rather than "Invalid Date".
const formatDate = (value) => {
  if (!value) return ''
  const d = new Date(value)
  // A malformed value must not render "Invalid Date"; show nothing instead.
  return Number.isNaN(d.getTime()) ? '' : localeDateFormat.format(d)
}

// Counts of zero are noise in an otherwise empty column, so show a dash.
const countOrDash = (n) => (n > 0 ? String(n) : '\u2014')

// Splits "Alex Morgan" into parts. Anything not two or more words is returned
// whole by every variant, so single-word names never render as blanks.
function splitName(name) {
  const parts = (name ?? '').trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return null
  const first = parts[0]
  const last = parts.length > 1 ? parts[parts.length - 1] : ''
  return { first, last, initials: parts.map((p) => p[0].toUpperCase()).join('') }
}

// The avatar views sit at the end, so the default rendering stays a name:
// the avatar alone, then the avatar together with the first name.
const AVATAR_VIEW = 6
const AVATAR_NAME_VIEW = 7

// Avatar images are proxied through Smoke: the browser has no Jira credentials.
const avatarSrc = (url) => `/api/jira/avatar?url=${encodeURIComponent(url)}`

// Renders a person column: an avatar on the last two views (when one exists),
// otherwise the name in the requested format.
function renderPerson(name, avatarUrl, view) {
  if ((view === AVATAR_VIEW || view === AVATAR_NAME_VIEW) && avatarUrl) {
    const img = (
      <img
        className="jira-avatar"
        src={avatarSrc(avatarUrl)}
        alt={name ?? ''}
        title={name ?? ''}
        loading="lazy"
      />
    )
    if (view === AVATAR_VIEW) return img
    const p = splitName(name)
    return (
      <span className="jira-person">
        {img}
        <span>{p ? p.first : (name ?? '')}</span>
      </span>
    )
  }
  return formatPerson(name, view)
}

// Index 0 is the plain name, so the default rendering is unchanged.
function formatPerson(name, view) {
  const p = splitName(name)
  if (!p) return name ?? ''
  if (!p.last) return name
  const i = ((view % 6) + 6) % 6
  switch (i) {
    case 1: return p.initials
    case 2: return `${p.first[0]}. ${p.last}`
    case 3: return `${p.first} ${p.last[0]}.`
    case 4: return p.last
    case 5: return p.first
    default: return name
  }
}

// Elapsed values for a running task at the current drift (seconds since the last snapshot).
// A stopped task is returned unchanged.
function liveRow(t, drift) {
  if (!t || !t.isTimerRunning) return t
  // The Log button offer is whole minutes, matching what the server
  // posts; leftover seconds are not something Jira can record.
  const timedSeconds = t.timedSeconds + drift
  const pendingSeconds = Math.floor(Math.max(0, t.pendingSeconds + drift) / 60) * 60
  return {
    ...t,
    timedSeconds,
    timedLabel: formatDuration(timedSeconds),
    pendingSeconds,
    logButtonLabel: formatDuration(pendingSeconds),
    canLogTime: pendingSeconds >= 60,
  }
}

// The clock, provided once for the table. Only the cells that show elapsed time read it,
// so a 1 s tick re-renders those cells and not the rows.
const DriftContext = createContext(0)

function TimerCell({ t }) {
  const drift = useContext(DriftContext)
  // The start/stop button lives in the headerless leading column, so this
  // cell holds only the elapsed value and stays vertically aligned.
  return (
    <td>
      <span className="jira-num jira-timer-value">{liveRow(t, drift).timedLabel}</span>
    </td>
  )
}

function LogTimeCell({ t, busy, onLogTime }) {
  const drift = useContext(DriftContext)
  const row = liveRow(t, drift)
  // Say why there is nothing to log, instead of leaving a dead button.
  if (!row.canLogTime) {
    return (
      <td>
        <span className="text-secondary" title="No unlogged time on this task today.">
          Nothing to log
        </span>
      </td>
    )
  }
  return (
    <td>
      <button className="btn btn-ghost btn-sm jira-logtime-btn" disabled={busy}
              onClick={() => onLogTime(t)}
              title={busy ? 'Another action is running - wait for it to finish.' : `Log ${row.logButtonLabel} to Jira`}>
        <Save />{row.logButtonLabel}
      </button>
    </td>
  )
}

// A relative age; it reads the clock so it keeps ticking while a timer runs.
function AgeCell({ value }) {
  useContext(DriftContext)
  return <td>{formatAgo(value)}</td>
}

// One table row. Memoized: it re-renders only when its own task or the table's shared props change,
// not on each clock tick or keystroke in the filter.
const JiraRow = memo(function JiraRow({
  t, visibleColumns, columnViews, typeByKey, statusColors, priorityColors, busy, tabbable, actions, setFocusId, setLogTimeTask,
}) {
  return (
    <tr data-id={t.id} tabIndex={tabbable ? 0 : -1}
        onFocus={(e) => { if (e.target === e.currentTarget) setFocusId(t.id) }}
        onKeyDown={(e) => actions.onRowKey(e, t)}
        className={[t.isTimerRunning ? 'running' : '', t.pinned ? 'pinned' : ''].filter(Boolean).join(' ')}
        onDoubleClick={() => window.open(t.issuePageUrl, '_blank')}>
      {/* Headerless leading cell: start/stop only, so the time
          column beside it stays vertically aligned. */}
      <td className="jira-col-TimerAction">
        <button className="btn btn-ghost btn-icon btn-sm" disabled={busy}
                onClick={() => actions.toggleTimer(t.id)} title={t.isTimerRunning ? 'Stop' : 'Start'}>
          {t.isTimerRunning ? <Square /> : <Play />}
        </button>
      </td>
      {visibleColumns.map((key) => <JiraCell key={key} col={key} t={t} busy={busy}
                                       onLogTime={setLogTimeTask}
                                       statusColors={statusColors}
                                       priorityColors={priorityColors}
                                       view={columnViews[key] ?? 0}
                                       colType={typeByKey[key]} />)}
      <td className="jira-col-Copy">
        <span className="jira-row-actions">
          <button className="btn btn-ghost btn-icon btn-sm jira-copy-btn"
                  onClick={() => actions.copyLink(t.issuePageUrl)}
                  title="Copy link to this ticket">
            <Link2 />
          </button>
          <button className="btn btn-ghost btn-icon btn-sm jira-menu-btn"
                  onClick={(e) => actions.openMenu(e, t)}
                  title="More actions">
            <MoreVertical />
          </button>
        </span>
      </td>
    </tr>
  )
})

function JiraCell({ col, t, busy, onLogTime, statusColors, priorityColors, view, colType }) {
  switch (col) {
    case 'Timer':
      return <TimerCell t={t} />
    case 'LoggedInJira':
      return <td className="jira-num">{t.jiraLoggedSummary}</td>
    case 'LogTime':
      return <LogTimeCell t={t} busy={busy} onLogTime={onLogTime} />
    case 'Summary':
      // The span is what actually overflows and ellipsizes; the cell's own
      // max-width: 0 (in CSS) removes the min-content floor that nowrap text
      // would otherwise impose on the column.
      return (
        <td className="jira-col-Summary">
          <span className="jira-summary-text" title={t.summary}>{t.summary}</span>
        </td>
      )
    case 'Key':
      return (
        <td>
          <a href={t.issuePageUrl} target="_blank" rel="noreferrer" className="jira-key">
            {t.key} <ExternalLink />
          </a>
        </td>
      )
    case 'Status':
      return (
        <td>
          <ColorChip name={t.status} colors={statusColors} />
        </td>
      )
    case 'Assignee':
      return <td>{renderPerson(t.assignee, t.assigneeAvatar, view)}</td>
    case 'Created':
      // View 0 is the absolute timestamp, view 1 the relative age.
      return view === 1 ? <AgeCell value={t.created} /> : <td>{t.created ? localeDate(new Date(t.created)) : ''}</td>
    case 'Creator':
      return <td>{renderPerson(t.creator, t.creatorAvatar, view)}</td>
    case 'Priority':
      return (
        <td>
          <ColorChip name={t.priority} colors={priorityColors} />
        </td>
      )
    case 'Reporter':
      return <td>{renderPerson(t.reporter, t.reporterAvatar, view)}</td>
    case 'IssueType':
      return <td>{t.issueType}</td>
    case 'Project':
      return <td>{t.project}</td>
    case 'Updated':
      // View 0 is the absolute timestamp, view 1 the relative age.
      return view === 1 ? <AgeCell value={t.updated} /> : <td>{formatDate(t.updated)}</td>
    case 'DueDate':
      return <td>{formatDate(t.dueDate)}</td>
    case 'Resolution':
      return <td>{t.resolution}</td>
    case 'ResolutionDate':
      return <td>{formatDate(t.resolutionDate)}</td>
    case 'Labels':
      return <td>{t.labels}</td>
    case 'Components':
      return <td>{t.components}</td>
    case 'Versions':
      return <td>{t.versions}</td>
    case 'FixVersions':
      return <td>{t.fixVersions}</td>
    case 'OriginalEstimate':
      return <td className="jira-num">{t.originalEstimate}</td>
    case 'RemainingEstimate':
      return <td className="jira-num">{t.remainingEstimate}</td>
    // Counts read better as a single number; zero shows as a dash so an empty
    // column does not look like a row of zeros.
    case 'Attachments':
      return <td className="jira-num">{countOrDash(t.attachmentCount)}</td>
    case 'Comments':
      return <td className="jira-num">{countOrDash(t.commentCount)}</td>
    case 'Watches':
      return <td className="jira-num">{countOrDash(t.watchCount)}</td>
    case 'Votes':
      return <td className="jira-num">{countOrDash(t.voteCount)}</td>
    case 'Progress':
      return <td className="jira-num">{t.progressPercent ? `${t.progressPercent}%` : ''}</td>
    case 'LastViewed':
      return <td>{formatDate(t.lastViewed)}</td>
    case 'Subtasks':
      return <td className="jira-num">{countOrDash(t.subtaskCount)}</td>
    case 'IssueLinks':
      return <td className="jira-num">{countOrDash(t.issueLinkCount)}</td>
    default: {
      // Anything not handled above is a custom field, keyed by its Jira field id.
      const raw = t.customValues?.[col] ?? ''
      if (!raw) return <td />

      if (colType === 'user' || colType === 'userarray') {
        // A multi-user picker arrives as a joined list; cycling formats (and the
        // avatar) only make sense for a single name, so those are left alone.
        // Custom user arrays are joined with "; " server-side, so a comma inside a
        // single person's name does not look like two people.
        const names = raw.split('; ')
        if (names.length > 1) return <td>{raw}</td>
        return <td>{renderPerson(raw, t.customAvatars?.[col], view)}</td>
      }

      if (colType === 'date' || colType === 'datetime') {
        return view === 1 ? <AgeCell value={raw} /> : <td>{formatDate(raw)}</td>
      }

      return <td>{raw}</td>
    }
  }
}

// A tinted chip for status/priority. The colour is a solid hex from the
// server's palette; the background is the same colour at low alpha so the
// text stays readable in both themes. Unknown names fall back to neutral gray.
function ColorChip({ name, colors }) {
  if (!name) return <span className="text-secondary">—</span>
  const color = colors?.[name] ?? '#6b7280'
  return (
    <span className="jira-chip" style={{ borderColor: color, color }}>
      {name}
    </span>
  )
}

function ColorsDialog({ statusColors, priorityColors, busy, onClose, onChange }) {
  // A pick is applied optimistically: while one PUT is in flight the shared
  // busy guard drops further calls, which without this made the swatch snap
  // back to the old colour and lost the edit.
  const [draft, setDraft] = useState({})

  const colorOf = (kind, name, colors) => draft[`${kind}:${name}`] ?? colors[name] ?? '#6b7280'

  const pick = (kind, name, color) => {
    setDraft((prev) => ({ ...prev, [`${kind}:${name}`]: color }))
    onChange(kind, name, color)
  }

  // Sorted so the list order does not shuffle when a colour is saved.
  const statuses = Object.keys(statusColors ?? {}).sort((a, b) => a.localeCompare(b))
  const priorities = Object.keys(priorityColors ?? {}).sort((a, b) => a.localeCompare(b))

  const section = (title, kind, names, colors) => (
    <div className="field">
      <label>{title}</label>
      {names.length === 0 && <div className="text-secondary">None found for this host.</div>}
      <div className="jira-color-list">
        {names.map((name) => (
          <div key={name} className="jira-color-row">
            <input
              type="color"
              value={colorOf(kind, name, colors)}
              onChange={(e) => pick(kind, name, e.target.value)}
            />
            <span>{name}</span>
          </div>
        ))}
      </div>
    </div>
  )

  return (
    <Dialog title="Colours" onClose={onClose}
            footer={<button className="btn btn-secondary" onClick={onClose}>Close</button>}>
      <div className="text-secondary" style={{ marginBottom: 12 }}>
        Click a swatch to repaint a status or priority.
      </div>
      {section('Statuses', 'status', statuses, statusColors ?? {})}
      {section('Priorities', 'priority', priorities, priorityColors ?? {})}
    </Dialog>
  )
}

function SaveQueryDialog({ initialName, onCancel, onSave }) {
  const [name, setName] = useState(initialName || '')
  return (
    <Dialog title="Save query" onClose={onCancel}
            footer={<>
              <button className="btn btn-secondary" onClick={onCancel}>Cancel</button>
              <button className="btn btn-primary" disabled={!name.trim()} onClick={() => onSave(name.trim())}>Save</button>
            </>}>
      <Field label="Name for this query">
        <input value={name} onChange={(e) => setName(e.target.value)} autoFocus />
      </Field>
    </Dialog>
  )
}

// Corrects today's tracked total when the timer was never started. Hours and
// minutes are separate fields because a duration input is awkward to type into.
function CorrectTimeDialog({ task, busy, onCancel, onSave }) {
  const current = Math.max(0, task.timedSeconds ?? 0)
  const [hours, setHours] = useState(String(Math.floor(current / 3600)))
  const [minutes, setMinutes] = useState(String(Math.floor((current % 3600) / 60)))

  const h = Number(hours)
  const m = Number(minutes)
  // Blank counts as zero so the user can clear a field without it turning into NaN.
  const valid =
    Number.isInteger(h) && h >= 0 &&
    Number.isInteger(m) && m >= 0 && m < 60

  return (
    <Dialog title="Correct time" onClose={onCancel}
            footer={<>
              <button className="btn btn-secondary" onClick={onCancel}>Cancel</button>
              <button className="btn btn-primary" disabled={!valid || busy}
                      onClick={() => onSave(h * 3600 + m * 60)}>
                Save
              </button>
            </>}>
      <div className="text-secondary" style={{ marginBottom: 12 }}>
        Set the total tracked today for {task.key}. Currently {formatDuration(current)}.
      </div>
      <div className="jira-correct-time">
        <Field label="Hours">
          <input type="number" min="0" step="1" value={hours}
                 onChange={(e) => setHours(e.target.value)} autoFocus />
        </Field>
        <Field label="Minutes">
          <input type="number" min="0" max="59" step="1" value={minutes}
                 onChange={(e) => setMinutes(e.target.value)} />
        </Field>
      </div>
      {!valid && (
        <div className="text-secondary">
          Enter whole hours and 0-59 minutes.
        </div>
      )}
    </Dialog>
  )
}

function LogTimeDialog({ task, onCancel, onLog }) {
  // Whole minutes pending, as the server computes them; the user may log fewer, never more.
  const maxMinutes = Math.max(1, Math.floor((task.pendingSeconds ?? 0) / 60))
  // Pre-fill with what was typed last time on this ticket, else the summary.
  const [description, setDescription] = useState(task.lastDescription || task.summary || '')
  const [minutes, setMinutes] = useState(maxMinutes)
  const valid = Number.isInteger(minutes) && minutes >= 1 && minutes <= maxMinutes && description.trim()
  // The server records the real start of the work; without one it assumes the work just ended.
  const started = task.pendingSinceUtc
    ? new Date(task.pendingSinceUtc)
    : new Date(Date.now() - minutes * 60000)
  return (
    <Dialog title="Log time" onClose={onCancel}
            footer={<>
              <button className="btn btn-secondary" onClick={onCancel}>Cancel</button>
              <button className="btn btn-primary" disabled={!valid} onClick={() => onLog(description.trim(), minutes)}>
                Log {formatDuration(minutes * 60)}
              </button>
            </>}>
      <Field label={<>Description for {task.key}</>}>
        <input value={description} onChange={(e) => setDescription(e.target.value)} autoFocus />
      </Field>
      <Field label={<>Minutes (1 to {maxMinutes})</>}>
        <input type="number" min={1} max={maxMinutes} value={Number.isNaN(minutes) ? '' : minutes}
               onChange={(e) => setMinutes(e.target.value === '' ? NaN : parseInt(e.target.value, 10))} />
      </Field>
      <div className="hint" data-testid="log-preview">
        Will log {formatDuration((Number.isNaN(minutes) ? 0 : minutes) * 60)} on {task.key}, started {started.toLocaleString()}, comment: “{description.trim()}”
      </div>
    </Dialog>
  )
}

// Branch name for a ticket, e.g. ABC-12-fix-login-bug (lowercase slug, at most 50 characters).
function branchName(t) {
  const slug = (t.summary ?? '').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 50).replace(/-+$/, '')
  return slug ? `${t.key}-${slug}` : t.key
}

// Column key to the row field it sorts by. Custom fields sort by their text value.
const SORT_FIELDS = {
  Timer: 'timedSeconds', LoggedInJira: 'loggedTodayByMeSeconds', LogTime: 'pendingSeconds',
  Summary: 'summary', Key: 'key', Status: 'status', Assignee: 'assignee', Created: 'created',
  Creator: 'creator', Priority: 'priority', Reporter: 'reporter', IssueType: 'issueType',
  Project: 'project', Updated: 'updated', DueDate: 'dueDate', Resolution: 'resolution',
  ResolutionDate: 'resolutionDate', Labels: 'labels', Components: 'components',
  Versions: 'versions', FixVersions: 'fixVersions', OriginalEstimate: 'originalEstimate',
  RemainingEstimate: 'remainingEstimate', Attachments: 'attachmentCount', Comments: 'commentCount',
  Watches: 'watchCount', Votes: 'voteCount', Progress: 'progressPercent', LastViewed: 'lastViewed',
  Subtasks: 'subtaskCount', IssueLinks: 'issueLinkCount',
}

const sortValue = (t, key) => (SORT_FIELDS[key] ? t[SORT_FIELDS[key]] : t.customValues?.[key])

// Empty values sort last in either direction would need dir awareness; they sort first-asc/last-desc
// consistently instead, which is predictable. Numbers compare numerically, text naturally ("ABC-9" < "ABC-10").
function compareValues(a, b) {
  const ea = a == null || a === ''
  const eb = b == null || b === ''
  if (ea || eb) return ea === eb ? 0 : (ea ? -1 : 1)
  if (typeof a === 'number' && typeof b === 'number') return a - b
  return String(a).localeCompare(String(b), undefined, { numeric: true, sensitivity: 'base' })
}

// Columns dialog: search box plus presets. "Show all" leaves custom fields alone because
// requesting every custom field makes the Jira search slow.
function ColumnsDialog({ columns, busy, onClose, onToggle, onPreset }) {
  const [q, setQ] = useState('')
  const shown = columns.filter((c) => c.header.toLowerCase().includes(q.trim().toLowerCase()))
  return (
    <Dialog title="Columns" onClose={onClose}>
      <div className="flex gap-8 items-center" style={{ marginBottom: 8, flexWrap: 'wrap' }}>
        <input value={q} onChange={(e) => setQ(e.target.value)} placeholder="Search columns" autoFocus style={{ flex: 1 }} />
        <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => onPreset('all')}
                title="Show every built-in column (custom fields stay as they are)">Show all</button>
        <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => onPreset('compact')}
                title="Timer, Log Time, Key, Summary and Status only">Compact</button>
        <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => onPreset('default')}>Reset to defaults</button>
      </div>
      <div className="flex" style={{ flexDirection: 'column', gap: 8, maxHeight: '60vh', overflowY: 'auto' }}>
        {shown.map((c) => (
          <label key={c.key} className="flex gap-8 items-center">
            <input type="checkbox" checked={c.visible} disabled={busy}
                   onChange={(e) => onToggle(c.key, e.target.checked)} />
            {c.header}{c.custom ? <span className="text-secondary"> (custom field)</span> : null}
          </label>
        ))}
        {shown.length === 0 && <span className="text-secondary">No column matches.</span>}
      </div>
    </Dialog>
  )
}

// Recent finished days: pick one, edit minutes per ticket (0 removes the entry).
function PastDaysDialog({ days, busy, onClose, onSave }) {
  const [date, setDate] = useState(days[0]?.date ?? '')
  const [edits, setEdits] = useState({})
  const day = days.find((d) => d.date === date) ?? days[0]
  return (
    <Dialog title="Past days" onClose={onClose}>
      {days.length === 0 ? <span className="text-secondary">No earlier days tracked yet.</span> : (
        <>
          <select value={day.date} onChange={(e) => { setDate(e.target.value); setEdits({}) }} style={{ marginBottom: 8 }}>
            {days.map((d) => <option key={d.date} value={d.date}>{d.date} - {formatDuration(d.totalSeconds)}</option>)}
          </select>
          {day.entries.map((e) => {
            const key = `${day.date}|${e.taskId}`
            const minutes = edits[key] ?? Math.round(e.seconds / 60)
            return (
              <div key={key} className="flex gap-8 items-center" style={{ marginBottom: 6 }}>
                <span className="jira-key">{e.key}</span>
                <span className="text-secondary" style={{ flex: 1, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{e.summary}</span>
                <input type="number" min={0} value={minutes} style={{ width: 80 }}
                       onChange={(ev) => setEdits({ ...edits, [key]: ev.target.value === '' ? '' : Number(ev.target.value) })} />
                <span className="text-secondary">min</span>
                <button className="btn btn-secondary btn-sm" disabled={busy || minutes === '' || minutes < 0}
                        onClick={() => onSave(day.date, e.taskId, Math.round(minutes * 60))}>Save</button>
              </div>
            )
          })}
        </>
      )}
    </Dialog>
  )
}
