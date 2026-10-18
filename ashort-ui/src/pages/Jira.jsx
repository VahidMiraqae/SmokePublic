import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  RefreshCw, Play, Square, Save, BookmarkPlus, Trash2, HelpCircle,
  LogOut, Clock, CheckCircle2, ExternalLink, Columns3,
} from 'lucide-react'
import { jiraApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import Dialog from '../components/Dialog.jsx'
import Loading from '../components/Loading.jsx'
import { formatDuration, formatAgo } from '../lib/duration.js'

const DEFAULT_JQL = 'Assignee = currentUser() AND status not in (Done, Closed, Cancelled)'

export default function Jira() {
  const [state, setState] = useState(null)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [jql, setJql] = useState(DEFAULT_JQL)
  const [selectedQuery, setSelectedQuery] = useState('')
  const [helpOpen, setHelpOpen] = useState(false)
  const [columnsOpen, setColumnsOpen] = useState(false)
  const [saveQueryOpen, setSaveQueryOpen] = useState(false)
  const [logTimeTask, setLogTimeTask] = useState(null)
  const toast = useToast()
  const pollRef = useRef(null)

  // Login form state
  const [host, setHost] = useState('')
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')

  // Stable identity: functional updates read the previous value instead of
  // closing over `host`/`username`. A dependency on those made `refresh`
  // (and therefore the mount effect) change on every keystroke in the login
  // form, re-fetching state per character typed.
  // When the last server snapshot arrived. Elapsed timers are derived from
  // this instead of re-fetching the whole table every second.
  const receivedAtRef = useRef(Date.now())
  const [now, setNow] = useState(() => Date.now())

  const apply = useCallback((s) => {
    if (!s) return
    receivedAtRef.current = Date.now()
    setState(s)
    setJql(s.jqlSearch ?? DEFAULT_JQL)
    setHost((prev) => (s.host && !prev ? s.host : prev))
    setUsername((prev) => (s.username && !prev ? s.username : prev))
  }, [])

  const refresh = useCallback(async () => {
    try {
      apply(await jiraApi.getState())
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setLoading(false)
    }
  }, [apply, toast])

  useEffect(() => { refresh() }, [refresh])

  // Tick the elapsed time locally while any timer runs. This replaced a 1 Hz
  // getState() poll that rebuilt and re-sent every row once a second.
  const anyRunning = !!state?.tasks?.some((t) => t.isTimerRunning)
  useEffect(() => {
    if (!anyRunning) return
    pollRef.current = setInterval(() => setNow(Date.now()), 1000)
    return () => clearInterval(pollRef.current)
  }, [anyRunning])

  // Reconcile with the server on focus/visibility rather than continuously.
  useEffect(() => {
    function reconcile() {
      if (document.visibilityState === 'hidden') return
      jiraApi.getState().then(apply).catch(() => {})
    }
    function onVisibility() { if (document.visibilityState === 'visible') reconcile() }
    window.addEventListener('focus', reconcile)
    document.addEventListener('visibilitychange', onVisibility)
    return () => {
      window.removeEventListener('focus', reconcile)
      document.removeEventListener('visibilitychange', onVisibility)
    }
  }, [apply])

  async function run(fn, successMessage) {
    if (busy) return
    setBusy(true)
    try {
      const s = await fn()
      if (s) apply(s)
      if (successMessage) toast(successMessage)
    } catch (e) {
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
    await run(() => jiraApi.setJql(jql))
  }

  function pickQuery(name) {
    setSelectedQuery(name)
    const q = state.savedQueries.find((x) => x.name === name)
    if (!q) return
    setJql(q.jql)
    run(() => jiraApi.setJql(q.jql))
  }

  async function deleteQuery() {
    if (!selectedQuery) return
    await run(() => jiraApi.deleteQuery(selectedQuery))
    setSelectedQuery('')
  }

  async function toggleTimer(taskId) {
    await run(() => jiraApi.toggleTimer(taskId))
  }

  async function submitLogTime(description) {
    const task = logTimeTask
    setLogTimeTask(null)
    if (!task) return
    setBusy(true)
    try {
      const r = await jiraApi.logTime(task.id, description)
      if (r.state) apply(r.state)
      toast(r.message)
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setBusy(false)
    }
  }

  async function toggleColumn(key, visible) {
    await run(() => jiraApi.setColumn(key, visible))
  }

  // These hooks must run on every render, including the logged-out and
  // loading ones, so they sit above the early returns. Their bodies already
  // tolerate a null `state`.
  const drift = state ? Math.max(0, Math.floor((now - receivedAtRef.current) / 1000)) : 0

  const totals = useMemo(() => {
    const running = state?.tasks?.some((t) => t.isTimerRunning)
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

  const tasks = useMemo(() => {
    const list = state?.tasks ?? []
    return list.map((t) => {
      const createdAgo = formatAgo(t.created)
      if (!t.isTimerRunning) return { ...t, createdAgo }

      // The Log button offer is whole minutes, matching what the server
      // posts; leftover seconds are not something Jira can record.
      const timedSeconds = t.timedSeconds + drift
      const pendingSeconds = Math.floor(Math.max(0, t.pendingSeconds + drift) / 60) * 60
      return {
        ...t,
        createdAgo,
        timedSeconds,
        timedLabel: formatDuration(timedSeconds),
        pendingSeconds,
        logButtonLabel: formatDuration(pendingSeconds),
        canLogTime: pendingSeconds >= 60,
      }
    })
  }, [state, drift])

  if (loading) return <Loading label="Jira" />

  if (!state?.loggedIn) {
    return (
      <div>
        <div className="page-header">
          <div>
            <h1>Jira</h1>
            <div className="subtitle">Sign in to browse and track your Jira issues.</div>
          </div>
        </div>
        <div className="section">
          <form onSubmit={login} style={{ maxWidth: 420 }}>
            <div className="field">
              <label>Host</label>
              <input value={host} onChange={(e) => setHost(e.target.value)} placeholder="https://jira.example.com" autoComplete="off" />
            </div>
            <div className="field">
              <label>Username</label>
              <input value={username} onChange={(e) => setUsername(e.target.value)} autoComplete="username" />
            </div>
            <div className="field">
              <label>Password</label>
              <input type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="current-password" />
              <div className="hint">Stored encrypted with Windows DPAPI, not in plaintext.</div>
            </div>
            <button className="btn btn-primary" disabled={busy}>Login</button>
          </form>
        </div>
      </div>
    )
  }

  const visibleColumns = state.columns.filter((c) => c.visible).map((c) => c.key)
  const headerByKey = Object.fromEntries(state.columns.map((c) => [c.key, c.header]))

  return (
    <div>
      <div className="page-header">
        <div>
          <h1>Jira</h1>
          <div className="subtitle">
            {state.jiraUser ? `Signed in as ${state.jiraUser}` : 'Signed in'}
          </div>
        </div>
        <div className="flex gap-8 items-center">
          <span className="text-secondary" title="Total time tracked today across all tasks">
            <Clock /> {totals.elapsed}
          </span>
          <span className="text-secondary" title="Total logged in Jira today, summed across the tasks currently shown">
            <CheckCircle2 /> {totals.logged}
          </span>
          <button className="btn btn-secondary btn-icon" onClick={() => run(() => jiraApi.refresh())} disabled={busy} title="Refresh"><RefreshCw /></button>
          <button className="btn btn-ghost btn-icon" onClick={() => run(() => jiraApi.logout())} title="Logout"><LogOut /></button>
        </div>
      </div>

      <div className="section">
        <div className="flex gap-8 items-center jira-toolbar">
          <input
            value={jql}
            onChange={(e) => setJql(e.target.value)}
            onKeyDown={(e) => { if (e.key === 'Enter') runQuery() }}
            placeholder="JQL query"
          />
          <button className="btn btn-secondary btn-icon" onClick={runQuery} disabled={busy} title="Run query"><RefreshCw /></button>
          <button className="btn btn-ghost btn-icon" onClick={() => setHelpOpen(true)} title="Query syntax help"><HelpCircle /></button>
          <button className="btn btn-ghost btn-icon" onClick={() => setSaveQueryOpen(true)} title="Save current query"><BookmarkPlus /></button>
          <select value={selectedQuery} onChange={(e) => pickQuery(e.target.value)} title="Saved queries" style={{ width: 160 }}>
            <option value="">Saved queries…</option>
            {state.savedQueries.map((q) => <option key={q.name} value={q.name}>{q.name}</option>)}
          </select>
          <button className="btn btn-ghost btn-icon" onClick={deleteQuery} disabled={!selectedQuery || busy} title="Delete selected saved query"><Trash2 /></button>
          <button className="btn btn-ghost btn-icon" onClick={() => setColumnsOpen(true)} title="Choose columns"><Columns3 /></button>
        </div>
      </div>

      <div className="section" style={{ paddingTop: 0, borderTop: 'none' }}>
        <div className="jira-scroll">
          <table>
            {/* Headerless leading column holds each row's start/stop button,
                so the time values to its right line up. Columns size to
                their content; only the timing cells are pinned. */}
            <colgroup>
              <col className="jira-col-TimerAction" />
              {visibleColumns.map((key) => (
                <col key={key} className={`jira-col-${key}`} />
              ))}
            </colgroup>
            <thead>
              <tr>
                <th className="jira-col-TimerAction" />
                {visibleColumns.map((key) => (
                  <th key={key} className={`jira-col-${key}`}>
                    {headerByKey[key]}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {tasks.map((t) => (
                <tr key={t.id} className={t.isTimerRunning ? 'running' : ''}
                    onDoubleClick={() => window.open(t.issuePageUrl, '_blank')}>
                  {/* Headerless leading cell: start/stop only, so the time
                      column beside it stays vertically aligned. */}
                  <td className="jira-col-TimerAction">
                    <button className="btn btn-ghost btn-icon btn-sm" disabled={busy}
                            onClick={() => toggleTimer(t.id)} title={t.isTimerRunning ? 'Stop' : 'Start'}>
                      {t.isTimerRunning ? <Square /> : <Play />}
                    </button>
                  </td>
                  {visibleColumns.map((key) => <JiraCell key={key} col={key} t={t} busy={busy}
                                                   onLogTime={setLogTimeTask} />)}
                </tr>
              ))}
              {tasks.length === 0 && (
                <tr><td colSpan={visibleColumns.length + 1}>
                  <span className="text-secondary">No issues. Adjust the JQL and refresh.</span>
                </td></tr>
              )}
            </tbody>
          </table>
        </div>
      </div>

      {helpOpen && (
        <Dialog title="Query syntax" onClose={() => setHelpOpen(false)}>
          <pre className="jql-help">{`Fields:  project, assignee, reporter, status, priority, created, updated, summary, text

Operators:  =  !=  >  >=  <  <=  ~ (contains)  in (...)  not in (...)  is / is not

Functions:  currentUser()  now()  startOfDay()  startOfWeek()

Combine with AND / OR / NOT, and sort with ORDER BY <field> ASC|DESC.

Examples:
  assignee = currentUser() AND status != Done
  project = SLWEB AND created >= -7d ORDER BY created DESC
  text ~ "login bug"`}</pre>
        </Dialog>
      )}

      {columnsOpen && (
        <Dialog title="Columns" onClose={() => setColumnsOpen(false)}>
          <div className="flex" style={{ flexDirection: 'column', gap: 8 }}>
            {state.columns.map((c) => (
              <label key={c.key} className="flex gap-8 items-center">
                <input type="checkbox" checked={c.visible} disabled={busy}
                       onChange={(e) => toggleColumn(c.key, e.target.checked)} />
                {c.header}
              </label>
            ))}
          </div>
        </Dialog>
      )}

      {saveQueryOpen && (
        <SaveQueryDialog
          initialName={selectedQuery}
          onCancel={() => setSaveQueryOpen(false)}
          onSave={async (name) => {
            setSaveQueryOpen(false)
            await run(() => jiraApi.saveQuery(name, jql), 'Query saved.')
            setSelectedQuery(name)
          }}
        />
      )}

      {logTimeTask && (
        <LogTimeDialog
          task={logTimeTask}
          onCancel={() => setLogTimeTask(null)}
          onLog={submitLogTime}
        />
      )}
    </div>
  )
}

function JiraCell({ col, t, busy, onLogTime }) {
  switch (col) {
    case 'Timer':
      // The start/stop button lives in the headerless leading column, so this
      // cell holds only the elapsed value and stays vertically aligned.
      return (
        <td>
          <span className="jira-num jira-timer-value">{t.timedLabel}</span>
        </td>
      )
    case 'LoggedInJira':
      return <td className="jira-num">{t.jiraLoggedSummary}</td>
    case 'LogTime':
      // Say why there is nothing to log, instead of leaving a dead button.
      if (!t.canLogTime) {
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
                  title={busy ? 'Another action is running - wait for it to finish.' : `Log ${t.logButtonLabel} to Jira`}>
            <Save />{t.logButtonLabel}
          </button>
        </td>
      )
    case 'Summary':
      return <td className="jira-col-Summary">{t.summary}</td>
    case 'Key':
      return (
        <td>
          <a href={t.issuePageUrl} target="_blank" rel="noreferrer" className="jira-key">
            {t.key} <ExternalLink />
          </a>
        </td>
      )
    case 'Status':
      return <td>{t.status}</td>
    case 'Assignee':
      return <td>{t.assignee}</td>
    case 'Created':
      return <td>{t.created ? new Date(t.created).toLocaleString() : ''}</td>
    case 'CreatedAgo':
      return <td>{t.createdAgo}</td>
    case 'Creator':
      return <td>{t.creator}</td>
    case 'Priority':
      return <td>{t.priority}</td>
    case 'Reporter':
      return <td>{t.reporter}</td>
    default:
      return <td />
  }
}

function SaveQueryDialog({ initialName, onCancel, onSave }) {
  const [name, setName] = useState(initialName || '')
  return (
    <Dialog title="Save query" onClose={onCancel}
            footer={<>
              <button className="btn btn-secondary" onClick={onCancel}>Cancel</button>
              <button className="btn btn-primary" disabled={!name.trim()} onClick={() => onSave(name.trim())}>Save</button>
            </>}>
      <div className="field">
        <label>Name for this query</label>
        <input value={name} onChange={(e) => setName(e.target.value)} autoFocus />
      </div>
    </Dialog>
  )
}

function LogTimeDialog({ task, onCancel, onLog }) {
  const [description, setDescription] = useState('')
  return (
    <Dialog title="Log time" onClose={onCancel}
            footer={<>
              <button className="btn btn-secondary" onClick={onCancel}>Cancel</button>
              <button className="btn btn-primary" disabled={!description.trim()} onClick={() => onLog(description.trim())}>
                Log {task.logButtonLabel}
              </button>
            </>}>
      <div className="field">
        <label>Description for {task.logButtonLabel} on {task.key}</label>
        <input value={description} onChange={(e) => setDescription(e.target.value)} autoFocus />
      </div>
    </Dialog>
  )
}
