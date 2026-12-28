import { createContext, memo, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import {
  RefreshCw, Play, Square, Save, BookmarkPlus, Trash2, HelpCircle, Clock, CheckCircle2, ExternalLink, Columns3, Link2,
  MoreVertical, Pin, PinOff, ArrowUp, ArrowDown, Copy, GitBranch,
} from 'lucide-react'
import { jiraApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import Loading from '../components/Loading.jsx'
import MenuPopup from '../components/MenuPopup.jsx'
import PagePending from '../components/PagePending.jsx'
import PageShell from '../components/PageShell.jsx'
import SearchField from '../components/SearchField.jsx'
import { formatDuration, formatAgo } from '../lib/duration.js'
import { useVisibilityRefresh } from '../lib/useVisibilityRefresh.js'
import { useAsyncEffect } from '../lib/useAsyncEffect.js'
import Field from '../components/Field.jsx'
import { askConfirm } from '../lib/confirm.js'
import { jiraBranchName } from '../lib/jiraBranch.js'
import JqlInput from './jira/JqlInput.jsx'
import {
  ColorsDialog, ColumnsDialog, CorrectTimeDialog, LogTimeDialog, PastDaysDialog, QueryHelpDialog, SaveQueryDialog,
} from './jira/dialogs.jsx'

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
  // The open row menu: which task, and where it opens.
  const [menu, setMenu] = useState(null)
  const closeMenu = useCallback(() => setMenu(null), [])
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
    if (!selectedQuery || !await askConfirm(`Delete the saved query '${selectedQuery}'?`, { action: 'Delete' })) return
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

  // Under its button, or at the pointer for a right click on the row (a link keeps the menu of the browser).
  function openMenu(e, task) {
    if (e.type === 'contextmenu') {
      if (e.target.closest('a')) return
      e.preventDefault()
      setMenu({ task, at: { left: e.clientX, top: e.clientY, above: e.clientY } })
      return
    }
    const r = e.currentTarget.getBoundingClientRect()
    setMenu({ task, at: { right: r.right, top: r.bottom + 4, above: r.top - 4 } })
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

  // Pinned tickets live in the bar under the table, so they
  // stay visible no matter where the table is scrolled. The server sends them
  // separately, so they are shown even when the current JQL no longer returns them.
  const pinnedTickets = (state?.pinnedTasks ?? []).map((t) => {
    const rest = { ...t, pinned: true }
    if (!t.isTimerRunning) return rest
    const timedSeconds = t.timedSeconds + drift
    return { ...rest, timedSeconds, timedLabel: formatDuration(timedSeconds) }
  })

  const setAuto = (m) => { setAutoMinutes(m); localStorage.setItem('jira.autoRefreshMinutes', String(m)) }
  const pick = (fn) => { const task = menu.task; setMenu(null); fn(task) }

  return (
    <PageShell
      title="Jira"
      fill
      status={state.jiraUser && <span title="Signed in">{state.jiraUser}</span>}
      actions={
          <>
            <span className="jira-total" title="Tracked today, all tasks"><Clock /> {totals.elapsed}</span>
            <span className="jira-total" title="Logged in Jira today, by the tasks shown"><CheckCircle2 /> {totals.logged}</span>
            <button className="btn btn-ghost btn-icon" onClick={() => run(() => jiraApi.refresh())} disabled={busy}
                    title={autoMinutes ? `Refresh (also every ${autoMinutes} min)` : 'Refresh'}><RefreshCw /></button>
            <button className="btn btn-ghost btn-icon" onClick={() => setColumnsOpen(true)} title="Columns"><Columns3 /></button>
            <ItemMenu item={{ kind: 'jira', id: 'jira', title: 'Jira' }} kebabClassName="" extra={[
              { label: 'Past days…', onClick: () => setPastOpen(true) },
              { label: 'Colours…', onClick: () => setColorsOpen(true) },
              ...[0, 5, 15].map((m) => ({
                label: `${m ? `Refresh every ${m} min` : 'No auto-refresh'}${m === autoMinutes ? ' \u2713' : ''}`,
                onClick: () => setAuto(m),
              })),
              { label: 'Sign out', disabled: busy, onClick: () => run(() => jiraApi.logout()) },
            ]} />
          </>
        }
    >
    <div className="jira-page">
      <div className="jira-toolbar">
        <select value={selectedQuery} onChange={(e) => pickQuery(e.target.value)} title="Saved queries" aria-label="Saved queries">
          <option value="">Saved queries</option>
          {state.savedQueries.map((q) => <option key={q.name} value={q.name}>{q.name}</option>)}
        </select>
        <JqlInput value={jql} onChange={setJql} onSubmit={runQuery}>
          <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={runQuery} disabled={busy} title="Run query (Enter)"><Play /></button>
          <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={() => setSaveQueryOpen(true)} title="Save query"><BookmarkPlus /></button>
          {selectedQuery && <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={deleteQuery} disabled={busy} title={`Delete '${selectedQuery}'`}><Trash2 /></button>}
          <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={() => setHelpOpen(true)} title="Query syntax"><HelpCircle /></button>
        </JqlInput>
        {/* Esc empties the box, and once more leaves it. */}
        <div className="jira-filter" title="Press / to filter" onKeyDown={(e) => { if (e.key === 'Escape') e.target.blur() }}>
          <SearchField inputRef={filterRef} value={filter} onChange={setFilter} label="Filter rows" />
          {filter && <span className="text-secondary">{rows.length} of {tasks.length}</span>}
        </div>
      </div>

      {(jqlError || state.refreshError) && (
        <div className="jira-error" role="alert">
          {jqlError
            ? `Jira rejected this query: ${jqlError} The table still shows the results of the last query that worked (${state.jqlSearch}).`
            : state.refreshErrorKind === 'jql'
              ? `Jira rejected the current query: ${state.refreshError} Rows below may be out of date.`
              : `${state.refreshError} Rows below may be out of date.`}
        </div>
      )}

        {querying && <Loading label="results" />}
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

      {helpOpen && <QueryHelpDialog onClose={() => setHelpOpen(false)} />}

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

      {menu && (
        <MenuPopup at={menu.at} onClose={closeMenu}>
          <button className="menu-item" role="menuitem" onClick={() => pick(togglePinned)}>{menu.task.pinned ? <PinOff /> : <Pin />} {menu.task.pinned ? 'Unpin' : 'Pin to the bottom'}</button>
          <button className="menu-item" role="menuitem" onClick={() => pick((t) => copyLink(t.issuePageUrl))}><Link2 /> Copy link</button>
          <button className="menu-item" role="menuitem" onClick={() => pick((t) => copyLink(t.key, 'Key'))}><Copy /> Copy key</button>
          <button className="menu-item" role="menuitem" onClick={() => pick((t) => copyLink(jiraBranchName(t), 'Branch name'))}><GitBranch /> Copy branch name</button>
          <button className="menu-item" role="menuitem" onClick={() => pick(setCorrectTimeTask)}><Clock /> Correct time…</button>
        </MenuPopup>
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
        <span className="text-secondary" title="Nothing to log: no unlogged time on this task today">
          {'\u2014'}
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
        onContextMenu={(e) => actions.openMenu(e, t)}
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
