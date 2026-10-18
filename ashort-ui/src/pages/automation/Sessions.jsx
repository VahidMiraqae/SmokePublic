import { useState, useEffect } from 'react'
import { FileSpreadsheet, FileText, ChevronDown, ChevronUp } from 'lucide-react'
import { managerApi, backends, absoluteUrl } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import Loading from '../../components/Loading.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import { useDebouncedValue } from '../../lib/debounce.js'
import { useStaleGuard } from '../../lib/useStaleGuard.js'

export default function Sessions() {
  const [sessions, setSessions] = useState([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(null)
  const [resultFilter, setResultFilter] = useState('')
  const [search, setSearch] = useState('')
  const [selected, setSelected] = useState(null)
  const [detail, setDetail] = useState(null)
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
        const params = { pageSize: 50 }
        if (resultFilter) params.result = resultFilter
        if (debouncedSearch) params.q = debouncedSearch
        const data = await managerApi.getSessions(params)
        if (guard.isStale(token)) return
        setSessions(data.items || [])
      } catch (e) {
        if (guard.isStale(token)) return
        setError(e.message)
      } finally {
        if (!guard.isStale(token)) setLoading(false)
      }
    })()
  }, [resultFilter, debouncedSearch, guard])

  async function viewDetail(sessionId) {
    // Bumping the token on close also discards a detail request still in
    // flight, so the panel cannot reappear after the row was collapsed.
    if (selected === sessionId) { setSelected(null); setDetail(null); detailGuard.next(); return }
    const token = guard.next()
    try {
      setSelected(sessionId)
      const data = await managerApi.getSession(sessionId)
      if (detailGuard.isStale(token)) return
      setDetail(data)
    } catch (e) {
      if (detailGuard.isStale(token)) return
      toast(e.message, 'error')
    }
  }

  async function handleExport(format) {
    window.open(absoluteUrl(backends.manager, `/sessions/export?format=${format}`), '_blank')
  }

  if (loading) return <Loading label="sessions" />

  return (
    <div>
      <div className="flex gap-8 mb-16">
        <select value={resultFilter} onChange={(e) => setResultFilter(e.target.value)} style={{ width: 'auto' }}>
          <option value="">All results</option>
          <option value="Success">Success</option>
          <option value="Failure">Failure</option>
          <option value="Interrupted">Interrupted</option>
        </select>
        <input placeholder="Search output…" value={search} onChange={(e) => setSearch(e.target.value)} />
        <button className="btn btn-secondary btn-icon" onClick={() => handleExport('csv')} title="Export CSV"><FileSpreadsheet /></button>
        <button className="btn btn-secondary btn-icon" onClick={() => handleExport('txt')} title="Export TXT"><FileText /></button>
      </div>

      <ErrorText message={error} />
      {sessions.length === 0 && !error && <p className="text-secondary">No sessions found.</p>}

      {sessions.length > 0 && (
        <table>
          <thead>
            <tr>
              <th>Job</th>
              <th>Trigger</th>
              <th>Start</th>
              <th>Result</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            {sessions.map((s) => (
              <tr key={s.sessionId}>
                <td>{s.jobId?.slice(0, 8)}</td>
                <td>{s.triggerType}</td>
                <td>{new Date(s.startTime).toLocaleString()}</td>
                <td>{s.result || 'Running'}</td>
                <td style={{ textAlign: 'right' }}>
                  <button className="btn btn-ghost btn-icon" onClick={() => viewDetail(s.sessionId)} title={selected === s.sessionId ? 'Hide details' : 'Show details'}>
                    {selected === s.sessionId ? <ChevronUp /> : <ChevronDown />}
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}

      {detail && (
        <div className="section">
          <h2 className="section-title">Session {selected?.slice(0, 8)}</h2>
          <div className="text-secondary mb-16">
            {detail.jobName} · {detail.triggerType} · {detail.result || 'Running'}
            {detail.startTime ? ` · Start: ${new Date(detail.startTime).toLocaleString()}` : ''}
            {detail.endTime ? ` · End: ${new Date(detail.endTime).toLocaleString()}` : ''}
          </div>
          {detail.tasks?.length > 0 && (
            <table>
              <thead>
                <tr>
                  <th>#</th>
                  <th>Task</th>
                  <th>Result</th>
                  <th>Exit</th>
                  <th>Output</th>
                </tr>
              </thead>
              <tbody>
                {detail.tasks.map((t) => (
                  <tr key={t.orderInSession}>
                    <td>{t.orderInSession}</td>
                    <td>{t.taskName}</td>
                    <td>{t.result}</td>
                    <td>{t.exitCode ?? '-'}</td>
                    <td style={{ maxWidth: 320, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                      {t.stdOut || t.stdErr || '-'}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
    </div>
  )
}
