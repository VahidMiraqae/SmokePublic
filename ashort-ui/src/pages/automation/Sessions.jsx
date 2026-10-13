import { useState, useEffect } from 'react'
import { managerApi, backends, absoluteUrl } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'

export default function Sessions() {
  const [sessions, setSessions] = useState([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(null)
  const [resultFilter, setResultFilter] = useState('')
  const [search, setSearch] = useState('')
  const [selected, setSelected] = useState(null)
  const [detail, setDetail] = useState(null)
  const toast = useToast()

  useEffect(() => { loadSessions() }, [resultFilter, search])

  async function loadSessions() {
    try {
      setError(null)
      const params = { pageSize: 50 }
      if (resultFilter) params.result = resultFilter
      if (search) params.q = search
      const data = await managerApi.getSessions(params)
      setSessions(data.items || [])
    } catch (e) {
      setError(e.message)
    } finally {
      setLoading(false)
    }
  }

  async function viewDetail(sessionId) {
    try {
      setSelected(sessionId)
      const data = await managerApi.getSession(sessionId)
      setDetail(data)
    } catch (e) {
      toast(e.message, 'error')
    }
  }

  async function handleExport(format) {
    try {
      window.open(absoluteUrl(backends.manager, `/sessions/export?format=${format}`), '_blank')
      toast(`Exporting as ${format.toUpperCase()}`)
    } catch (e) {
      toast(e.message, 'error')
    }
  }

  function resultBadge(result) {
    if (result === 'Success') return <span className="badge badge-success">Success</span>
    if (result === 'Failure') return <span className="badge badge-danger">Failure</span>
    if (result === 'Interrupted') return <span className="badge badge-warning">Interrupted</span>
    return <span className="badge badge-neutral">{result || 'Running'}</span>
  }

  if (loading) return <p className="text-center text-secondary mt-16">Loading sessions...</p>

  return (
    <>
      <h1 className="mb-16">Session History</h1>

      <div className="card">
        <div className="flex gap-8 mb-16" style={{ flexWrap: 'wrap', justifyContent: 'space-between' }}>
          <div className="flex gap-8" style={{ flex: 1 }}>
            <select value={resultFilter} onChange={e => setResultFilter(e.target.value)} style={{ width: 'auto' }}>
              <option value="">All Results</option>
              <option value="Success">Success</option>
              <option value="Failure">Failure</option>
              <option value="Interrupted">Interrupted</option>
            </select>
            <input
              placeholder="Search output..."
              value={search}
              onChange={e => setSearch(e.target.value)}
              style={{ width: 'auto', flex: 1 }}
            />
          </div>
          <div className="flex gap-8">
            <button className="btn btn-outline btn-sm" onClick={() => handleExport('csv')}>Export CSV</button>
            <button className="btn btn-outline btn-sm" onClick={() => handleExport('txt')}>Export TXT</button>
          </div>
        </div>

        {error && <p className="text-secondary">{error}</p>}

        {sessions.length === 0 && !error && (
          <p className="text-secondary text-center">No sessions found.</p>
        )}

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
              {sessions.map(s => (
                <tr key={s.sessionId}>
                  <td>{s.jobId?.slice(0, 8)}</td>
                  <td>{s.triggerType}</td>
                  <td>{new Date(s.startTime).toLocaleString()}</td>
                  <td>{resultBadge(s.result)}</td>
                  <td>
                    <button className="btn btn-outline btn-sm" onClick={() => viewDetail(s.sessionId)}>
                      {selected === s.sessionId ? 'Loading...' : 'View'}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>

      {detail && (
        <div className="card mt-16">
          <div className="card-header">
            Session Detail
            <button className="btn btn-outline btn-sm" onClick={() => { setSelected(null); setDetail(null) }}>Close</button>
          </div>
          <div className="text-secondary mb-16">
            Job: {detail.jobName} / Trigger: {detail.triggerType} / Result: {resultBadge(detail.result)}
          </div>
          <div className="text-secondary mb-16">
            {detail.startTime && `Start: ${new Date(detail.startTime).toLocaleString()}`}
            {detail.endTime && ` / End: ${new Date(detail.endTime).toLocaleString()}`}
          </div>
          {detail.tasks && detail.tasks.length > 0 && (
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
                {detail.tasks.map(t => (
                  <tr key={t.orderInSession}>
                    <td>{t.orderInSession}</td>
                    <td>{t.taskName}</td>
                    <td>{resultBadge(t.result)}</td>
                    <td>{t.exitCode ?? '-'}</td>
                    <td style={{ maxWidth: 300, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                      {t.stdOut || t.stdErr || '-'}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
    </>
  )
}
