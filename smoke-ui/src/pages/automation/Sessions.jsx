import { Fragment, useState, useEffect } from 'react'
import { useSearchParams } from 'react-router-dom'
import { FileSpreadsheet, FileText, ChevronDown, ChevronUp } from 'lucide-react'
import { managerApi, backends, absoluteUrl } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import Loading from '../../components/Loading.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import { useDebouncedValue } from '../../lib/debounce.js'
import { useStaleGuard } from '../../lib/useStaleGuard.js'
import { fmtDateTime } from '../../lib/dateFmt.js'
import { formatDuration } from '../../lib/duration.js'

const PAGE_SIZE = 25

const RESULT_FILTERS = [
  { value: '', label: 'All' },
  { value: 'Failure', label: 'Failed' },
  { value: 'Success', label: 'Succeeded' },
  { value: 'Interrupted', label: 'Interrupted' },
]

function resultLabel(result) {
  if (result === 'Success') return 'Succeeded'
  if (result === 'Failure') return 'Failed'
  if (!result) return 'Running'
  return result
}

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

export default function Sessions() {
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
  // A link can ask for one run to be opened straight away: /automation?tab=sessions&session=<id>
  // is where the designer's run panel sends you. The id is read from the address on the first
  // render because the tab container rewrites the query string as it picks the tab.
  const [requestedSession, setRequestedSession] = useState(() => {
    const fromUrl = new URLSearchParams(window.location.search).get('session')
    const id = Number(fromUrl)
    return fromUrl && Number.isFinite(id) ? id : null
  })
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
  }, [resultFilter, debouncedSearch, searchAll, guard])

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

  function toggle(sessionId) {
    if (selected === sessionId) {
      detailGuard.next()
      setSelected(null)
      setDetail(null)
      return
    }
    setSelected(sessionId)
    setDetail(null)
    loadDetail(sessionId)
  }

  function refreshDetail() {
    setDetail(null)
    loadDetail(selected)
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
    setSelected(requestedSession)
    setDetail(null)
    loadDetail(requestedSession)
  }, [requestedSession])

  function handleExport(format) {
    const qs = new URLSearchParams({ format })
    if (resultFilter) qs.set('result', resultFilter)
    window.open(absoluteUrl(backends.manager, `/sessions/export?${qs}`), '_blank')
  }

  if (loading) return <Loading label="sessions" />

  const filtered = resultFilter || debouncedSearch

  return (
    <div>
      <div className="flex gap-8 mb-16" style={{ alignItems: 'center', flexWrap: 'wrap' }}>
        <div className="segmented">
          {RESULT_FILTERS.map((f) => (
            <button
              key={f.value}
              className={`segmented-item${resultFilter === f.value ? ' active' : ''}`}
              onClick={() => setResultFilter(f.value)}
            >
              {f.label}
            </button>
          ))}
        </div>
        <input
          placeholder="Search output…"
          value={search}
          onChange={(e) => { setSearch(e.target.value); setSearchAll(false) }}
          style={{ maxWidth: 260 }}
        />
        <div className="flex gap-8" style={{ marginLeft: 'auto' }}>
          <button className="btn btn-ghost" onClick={() => handleExport('csv')}>
            <FileSpreadsheet /> CSV
          </button>
          <button className="btn btn-ghost" onClick={() => handleExport('txt')}>
            <FileText /> TXT
          </button>
        </div>
      </div>

      {searchedFrom && !error && (
        <div className="flex gap-8 items-center text-secondary" style={{ marginBottom: 8 }}>
          Searched the runs since {fmtDateTime(searchedFrom)}.
          <button className="btn btn-ghost btn-sm" onClick={() => setSearchAll(true)}>Search all runs</button>
        </div>
      )}
      <ErrorText message={error} />
      {!error && sessions.length === 0 && (
        <p className="text-secondary">
          {filtered ? 'No sessions match these filters.' : 'No runs yet. Each job run appears here.'}
        </p>
      )}

      {sessions.length > 0 && (
        <>
          <div className="text-secondary" style={{ marginBottom: 8 }}>
            {sessions.length < total
              ? `Showing ${sessions.length} of ${total}`
              : `${total} session${total === 1 ? '' : 's'}`}
          </div>
          <table>
            <thead>
              <tr>
                <th>Job</th>
                <th>Started</th>
                <th>Duration</th>
                <th>Trigger</th>
                <th>Result</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {sessions.map((s) => {
                const open = selected === s.sessionId
                return (
                  <Fragment key={s.sessionId}>
                    <tr onClick={() => toggle(s.sessionId)} style={{ cursor: 'pointer' }}>
                      <td>{s.jobName || s.jobId?.slice(0, 8)}</td>
                      <td>{fmtDateTime(s.startTime)}</td>
                      <td className="text-secondary">
                        {durationOf(s.startTime, s.endTime) ?? (s.result ? '—' : 'running')}
                      </td>
                      <td className="text-secondary">{s.triggerType}</td>
                      <td className={s.result === 'Failure' ? 'text-danger' : undefined}>
                        {resultLabel(s.result)}
                      </td>
                      <td style={{ textAlign: 'right' }}>
                        <button
                          className="btn btn-ghost btn-icon"
                          aria-expanded={open}
                          aria-label={open ? 'Hide details' : 'Show details'}
                          onClick={(e) => { e.stopPropagation(); toggle(s.sessionId) }}
                        >
                          {open ? <ChevronUp /> : <ChevronDown />}
                        </button>
                      </td>
                    </tr>
                    {open && (
                      <tr>
                        <td colSpan={6} style={{ background: 'var(--surface-muted)' }}>
                          <SessionSteps detail={detail} onRefresh={refreshDetail} />
                        </td>
                      </tr>
                    )}
                  </Fragment>
                )
              })}
            </tbody>
          </table>
          {sessions.length < total && (
            <div style={{ marginTop: 16 }}>
              <button className="btn btn-secondary" onClick={loadMore} disabled={loadingMore}>
                {loadingMore ? 'Loading…' : 'Load more'}
              </button>
            </div>
          )}
        </>
      )}
    </div>
  )
}

function SessionSteps({ detail, onRefresh }) {
  if (!detail) return <p className="text-secondary" style={{ margin: '12px 0' }}>Loading steps…</p>

  const tasks = detail.tasks || []
  const failed = tasks.find((t) => t.result === 'Failed')
  const duration = durationOf(detail.startTime, detail.endTime)

  let summary
  if (!detail.result) summary = 'Still running'
  else if (failed) summary = `Failed at step ${failed.orderInSession + 1}: ${failed.taskName}`
  else if (detail.result === 'Interrupted') summary = 'Interrupted before finishing'
  else summary = 'Succeeded'

  return (
    <div style={{ padding: '12px 0' }}>
      <div className="flex" style={{ justifyContent: 'space-between', alignItems: 'baseline', gap: 16 }}>
        <div>
          <strong className={failed ? 'text-danger' : undefined}>{summary}</strong>
          <div className="text-secondary" style={{ fontSize: 13, marginTop: 2 }}>
            {[detail.jobName, detail.triggerType, fmtDateTime(detail.startTime), duration].filter(Boolean).join(' · ')}
          </div>
        </div>
        <button className="btn btn-ghost" onClick={onRefresh}>Refresh</button>
      </div>

      {tasks.length === 0 ? (
        <p className="text-secondary" style={{ marginTop: 12 }}>No steps recorded.</p>
      ) : (
        <table style={{ marginTop: 12 }}>
          <thead>
            <tr>
              <th style={{ width: 40 }}>#</th>
              <th>Step</th>
              <th>Result</th>
              <th>Time</th>
              <th>Exit</th>
            </tr>
          </thead>
          <tbody>
            {tasks.map((t) => (
              <StepRows key={t.orderInSession} task={t} openByDefault={t.result === 'Failed'} />
            ))}
          </tbody>
        </table>
      )}
    </div>
  )
}

function StepRows({ task, openByDefault }) {
  const [showOutput, setShowOutput] = useState(openByDefault)
  const hasOutput = Boolean(task.stdOut || task.stdErr)

  return (
    <>
      <tr>
        <td className="text-secondary">{task.orderInSession + 1}</td>
        <td>
          {task.taskName}
          {hasOutput && (
            <button
              className="btn btn-ghost"
              style={{ marginLeft: 8, padding: '0 6px', fontSize: 12 }}
              onClick={() => setShowOutput((v) => !v)}
            >
              {showOutput ? 'Hide output' : 'Show output'}
            </button>
          )}
        </td>
        <td className={task.result === 'Failed' ? 'text-danger' : 'text-secondary'}>{task.result}</td>
        <td className="text-secondary">{durationOf(task.startTime, task.endTime) ?? '—'}</td>
        <td className="text-secondary">{task.exitCode ?? '—'}</td>
      </tr>
      {hasOutput && showOutput && (
        <tr>
          <td></td>
          <td colSpan={4}>
            {task.stdOut && (
              <pre style={{ whiteSpace: 'pre-wrap', maxHeight: 240, overflow: 'auto', margin: '4px 0', fontSize: 12 }}>
                {task.stdOut}
              </pre>
            )}
            {task.stdErr && (
              <pre className="text-danger" style={{ whiteSpace: 'pre-wrap', maxHeight: 240, overflow: 'auto', margin: '4px 0', fontSize: 12 }}>
                {task.stdErr}
              </pre>
            )}
          </td>
        </tr>
      )}
    </>
  )
}
