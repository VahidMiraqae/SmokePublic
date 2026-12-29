import { useState, useEffect } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Download, History, RefreshCw } from 'lucide-react'
import { managerApi, backends, absoluteUrl } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import PageShell from '../../components/PageShell.jsx'
import Loading from '../../components/Loading.jsx'
import EmptyState from '../../components/EmptyState.jsx'
import SearchField from '../../components/SearchField.jsx'
import Segmented from '../../components/Segmented.jsx'
import MenuPopup, { useMenu } from '../../components/MenuPopup.jsx'
import { clickable } from '../../lib/clickable.js'
import ErrorText from '../../components/ErrorText.jsx'
import { useDebouncedValue } from '../../lib/debounce.js'
import { useStaleGuard } from '../../lib/useStaleGuard.js'
import { fmtDateTime } from '../../lib/dateFmt.js'
import { formatDuration } from '../../lib/duration.js'
import { resultLabel } from './results.js'

const PAGE_SIZE = 25

const RESULT_FILTERS = [
  { value: '', label: 'All' },
  { value: 'Failure', label: 'Failed' },
  { value: 'Success', label: 'Succeeded' },
  { value: 'Interrupted', label: 'Interrupted' },
]

function durationOf(start, end) {
  if (!start || !end) return null
  const ms = new Date(end) - new Date(start)
  return Number.isNaN(ms) || ms < 0 ? null : formatDuration(ms / 1000)
}

// A text search looks at the last days only, because it reads every task's whole output; with "all" it starts at the
// first run there can be.
const FIRST_RUN = '1970-01-01T00:00:00Z'

function listParams(page, result, q, searchAll) {
  const params = { pageSize: PAGE_SIZE, page }
  if (result) params.result = result
  if (q) params.q = q
  if (q && searchAll) params.from = FIRST_RUN
  return params
}

// Every run, newest first, and the steps of the one that is selected.
export default function Sessions({ frame }) {
  const [sessions, setSessions] = useState([])
  const [total, setTotal] = useState(0)
  const [page, setPage] = useState(1)
  const [searchAll, setSearchAll] = useState(false)
  const [searchedFrom, setSearchedFrom] = useState(null)
  const [loading, setLoading] = useState(true)
  const [loadingMore, setLoadingMore] = useState(false)
  const [error, setError] = useState(null)
  const [resultFilter, setResultFilter] = useState('')
  const [search, setSearch] = useState('')
  const [selected, setSelected] = useState(null)
  const [detail, setDetail] = useState(null)
  const [reloads, setReloads] = useState(0)
  const exportMenu = useMenu()
  // A link can ask for one run to be opened straight away: /automation?tab=sessions&session=<id>
  // is where the designer's run panel sends you. The id is read from the address on the first
  // render because the tab container rewrites the query string as it picks the tab.
  const [requestedSession, setRequestedSession] = useState(() => new URLSearchParams(window.location.search).get('session') || null)
  const [, setSearchParams] = useSearchParams()
  const toast = useToast()
  const guard = useStaleGuard()
  // Separate guard so a list refetch cannot invalidate an in-flight detail load.
  const detailGuard = useStaleGuard()
  const debouncedSearch = useDebouncedValue(search, 300)

  useEffect(() => {
    // Discard responses that arrive after a newer filter/search request.
    const token = guard.next()
    ;(async () => {
      try {
        setError(null)
        const data = await managerApi.getSessions(listParams(1, resultFilter, debouncedSearch, searchAll))
        if (guard.isStale(token)) return
        setSessions(data.items || [])
        setTotal(data.totalCount ?? 0)
        setSearchedFrom(data.searchedFrom ?? null)
        setPage(1)
      } catch (e) {
        if (guard.isStale(token)) return
        setError(e.message)
      } finally {
        if (!guard.isStale(token)) setLoading(false)
      }
    })()
  }, [resultFilter, debouncedSearch, searchAll, reloads, guard])

  async function loadMore() {
    const next = page + 1
    const token = guard.next()
    setLoadingMore(true)
    try {
      const data = await managerApi.getSessions(listParams(next, resultFilter, debouncedSearch, searchAll))
      if (guard.isStale(token)) return
      setSessions((prev) => [...prev, ...(data.items || [])])
      setTotal(data.totalCount ?? total)
      setPage(next)
    } catch (e) {
      if (guard.isStale(token)) return
      toast(e.message, 'error')
    } finally {
      if (!guard.isStale(token)) setLoadingMore(false)
    }
  }

  async function loadDetail(sessionId) {
    const token = detailGuard.next()
    try {
      const data = await managerApi.getSession(sessionId)
      if (detailGuard.isStale(token)) return
      setDetail(data)
    } catch (e) {
      if (detailGuard.isStale(token)) return
      setSelected(null)
      setDetail(null)
      toast(e.message, 'error')
    }
  }

  function open(sessionId) {
    setSelected(sessionId)
    setDetail(null)
    loadDetail(sessionId)
  }

  function refresh() {
    setReloads((n) => n + 1)
    if (selected !== null) loadDetail(selected)
  }

  // Open the linked run once, then drop the parameter so a refresh does not reopen it.
  useEffect(() => {
    if (requestedSession === null) return
    const params = new URLSearchParams(window.location.search)
    if (params.has('session')) {
      params.delete('session')
      setSearchParams(params, { replace: true })
    }
    setRequestedSession(null)
    open(requestedSession)
  }, [requestedSession])

  function handleExport(format) {
    const qs = new URLSearchParams({ format })
    if (resultFilter) qs.set('result', resultFilter)
    window.open(absoluteUrl(backends.manager, `/sessions/export?${qs}`), '_blank')
  }

  const filtered = resultFilter || debouncedSearch

  return (
    <PageShell {...frame} fill actions={
      <>
        <button ref={exportMenu.anchorRef} className="btn btn-ghost btn-icon" onClick={exportMenu.toggle} title="Export" aria-label="Export" aria-haspopup="menu" aria-expanded={!!exportMenu.at}><Download /></button>
        {exportMenu.at && (
          <MenuPopup at={exportMenu.at} onClose={exportMenu.close}>
            <button role="menuitem" className="menu-item" onClick={() => { exportMenu.close(); handleExport('csv') }}>As CSV</button>
            <button role="menuitem" className="menu-item" onClick={() => { exportMenu.close(); handleExport('txt') }}>As text</button>
          </MenuPopup>
        )}
        <button className="btn btn-ghost btn-icon" onClick={refresh} title="Refresh" aria-label="Refresh"><RefreshCw /></button>
      </>
    }>
      <div className="toolbar">
        <Segmented label="Result" options={RESULT_FILTERS} value={resultFilter} onChange={setResultFilter} />
        <SearchField value={search} onChange={(v) => { setSearch(v); setSearchAll(false) }} label="Search the output" />
        {searchedFrom && !error && (
          <span className="text-secondary">
            Since {fmtDateTime(searchedFrom)} <button className="btn btn-ghost btn-sm" onClick={() => setSearchAll(true)}>Search all runs</button>
          </span>
        )}
        {sessions.length > 0 && <span className="text-secondary toolbar-end">{sessions.length < total ? `${sessions.length} of ${total}` : total}</span>}
      </div>
      <ErrorText message={error} className="mb-8" onRetry={refresh} />
      {loading && <Loading label="runs" />}
      {!loading && !error && sessions.length === 0 && selected === null && (
        <EmptyState icon={History} title={filtered ? 'No matching runs' : 'No runs yet'} />
      )}

      {(sessions.length > 0 || selected !== null) && (
        <div className="duo-frame">
          <div className="duo">
            <section className="pane" aria-label="Runs">
              <div className="pane-scroll lines one cards">
                {sessions.map((s) => (
                  <div key={s.sessionId} className={`line clickable${selected === s.sessionId ? ' selected' : ''}`} {...clickable(() => open(s.sessionId))}>
                    <span className="row-text">
                      <div>{s.jobName || s.jobId?.slice(0, 8)}</div>
                      <div className="list-sub">{[fmtDateTime(s.startTime), durationOf(s.startTime, s.endTime), s.triggerType].filter(Boolean).join(' · ')}</div>
                    </span>
                    <span className={`line-note${s.result === 'Failure' ? ' text-danger' : ''}`}>{resultLabel(s.result)}</span>
                  </div>
                ))}
                {sessions.length < total && (
                  <button className="btn btn-ghost btn-sm" onClick={loadMore} disabled={loadingMore}>{loadingMore ? 'Loading…' : 'Show more'}</button>
                )}
              </div>
            </section>
            <section className="pane" aria-label="Steps">
              {selected === null ? <div className="pane-scroll"><EmptyState title="Select a run" /></div> : <RunSteps detail={detail} />}
            </section>
          </div>
        </div>
      )}
    </PageShell>
  )
}

function RunSteps({ detail }) {
  if (!detail) return <div className="pane-body"><Loading label="steps" /></div>

  const tasks = detail.tasks || []
  const failed = tasks.find((t) => t.result === 'Failed')

  let summary
  if (!detail.result) summary = 'Still running'
  else if (failed) summary = `Failed at step ${failed.orderInSession + 1}: ${failed.taskName}`
  else if (detail.result === 'Interrupted') summary = 'Interrupted before finishing'
  else summary = resultLabel(detail.result)

  return (
    <>
      <div className="pane-head">
        <h2>{detail.jobName}</h2>
        <span className={failed || detail.result === 'Failure' ? 'text-danger' : 'text-secondary'}>{summary}</span>
        <span className="pane-end text-secondary">
          {[detail.triggerType, fmtDateTime(detail.startTime), durationOf(detail.startTime, detail.endTime)].filter(Boolean).join(' · ')}
        </span>
      </div>
      <div className="pane-scroll">
        {tasks.length === 0 && <span className="text-secondary">No steps recorded</span>}
        {tasks.map((t) => <StepResult key={t.orderInSession} task={t} />)}
      </div>
    </>
  )
}

function StepResult({ task }) {
  const hasOutput = Boolean(task.stdOut || task.stdErr)
  const head = (
    <>
      <span className="flow-step-number">{task.orderInSession + 1}</span>
      <strong className="grow">{task.taskName}</strong>
      <span className={task.result === 'Failed' ? 'text-danger' : 'text-secondary'}>{task.result}</span>
      {task.exitCode != null && <span className="text-secondary">exit {task.exitCode}</span>}
      <span className="text-secondary">{durationOf(task.startTime, task.endTime)}</span>
    </>
  )
  if (!hasOutput) return <div className="flow-result"><div className="flow-result-head">{head}</div></div>
  return (
    <details className="flow-result" open={task.result === 'Failed'}>
      <summary className="flow-result-head" title="Output">{head}</summary>
      <div className="flow-result-output">
        {task.stdOut && <pre>{task.stdOut}</pre>}
        {task.stdErr && <pre className="text-danger">{task.stdErr}</pre>}
      </div>
    </details>
  )
}
