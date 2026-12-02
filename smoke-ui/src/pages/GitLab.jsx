import { useCallback, useEffect, useState } from 'react'
import { RefreshCw, ExternalLink } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import Loading from '../components/Loading.jsx'
import { gitlabApi } from '../api.js'

const card = { border: '1px solid var(--border)', borderRadius: 8, padding: 14, background: 'var(--surface)' }
const row = { display: 'flex', alignItems: 'center', gap: 12, padding: '8px 0', borderBottom: '1px solid var(--border)', minWidth: 0 }

// One merge request. The title opens it in GitLab.
function MergeRequestRow({ mr }) {
  return (
    <div style={row}>
      <div style={{ flex: 1, minWidth: 0 }}>
        <a href={mr.webUrl} target="_blank" rel="noreferrer" style={{ fontWeight: 500, display: 'flex', gap: 6, alignItems: 'center', minWidth: 0 }}>
          <span style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{mr.title}</span>
          <ExternalLink size={12} style={{ flexShrink: 0 }} />
        </a>
        <div className="text-secondary" style={{ fontSize: 12, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
          {mr.project} !{mr.iid} · {mr.author} → {mr.targetBranch}
        </div>
      </div>
      {mr.draft && <span className="text-secondary" style={{ fontSize: 12 }}>Draft</span>}
      <span className="text-secondary" style={{ fontSize: 12, whiteSpace: 'nowrap' }}>
        {mr.updatedAt ? new Date(mr.updatedAt).toLocaleString() : ''}
      </span>
    </div>
  )
}

// Shows the rows that match the filter text. The count shows matches when a filter is set.
function Section({ title, total, items, query }) {
  const q = query.trim().toLowerCase()
  const shown = q ? items.filter((mr) => [mr.title, mr.project, mr.author, mr.targetBranch].some((v) => v.toLowerCase().includes(q))) : items
  return (
    <div style={{ ...card, marginBottom: 12 }}>
      <div style={{ fontWeight: 500, marginBottom: 4 }}>{title} ({q ? `${shown.length} of ${total}` : total})</div>
      {shown.length === 0 && <p className="text-secondary" style={{ margin: '8px 0' }}>{items.length === 0 ? 'None.' : 'No matches.'}</p>}
      {shown.map((mr) => <MergeRequestRow key={mr.id} mr={mr} />)}
    </div>
  )
}

export default function GitLab() {
  const [data, setData] = useState(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [query, setQuery] = useState('')

  const load = useCallback(() => {
    setBusy(true)
    return gitlabApi.mergeRequests()
      .then((r) => { setData(r); setError('') })
      .catch((e) => setError(e.message))
      .finally(() => setBusy(false))
  }, [])

  // Refreshes every minute, the same interval as the top bar count. Also refreshes when the window comes back into view,
  // since timers are slowed while the window is hidden.
  useEffect(() => {
    load()
    const timer = setInterval(load, 60000)
    const onVisible = () => { if (document.visibilityState === 'visible') load() }
    document.addEventListener('visibilitychange', onVisible)
    return () => { clearInterval(timer); document.removeEventListener('visibilitychange', onVisible) }
  }, [load])

  if (!data && !error) return <Loading label="GitLab" />

  return (
    <>
      <PageHeader title="GitLab" subtitle="Open merge requests. The token is read from the Vault entry named GitLab."
        actions={<button className="btn btn-secondary" onClick={load} disabled={busy}><RefreshCw /> Refresh</button>} />
      {error && <p style={{ color: '#dc2626' }}>{error}</p>}
      {data && (
        <>
          <input className="input" placeholder="Filter by title, project, author or branch" value={query}
            onChange={(e) => setQuery(e.target.value)} style={{ marginBottom: 12, maxWidth: 420 }} />
          <Section title="Assigned to me" total={data.assignedTotal} items={data.assigned} query={query} />
          <Section title="All open" total={data.openTotal} items={data.open} query={query} />
        </>
      )}
    </>
  )
}
