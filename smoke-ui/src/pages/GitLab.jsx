import { useEffect, useState } from 'react'
import { RefreshCw } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import PagePending from '../components/PagePending.jsx'
import Panel from '../components/Panel.jsx'
import SearchField from '../components/SearchField.jsx'
import ErrorText from '../components/ErrorText.jsx'
import { useResource } from '../lib/useResource.js'
import { fmtDateTime } from '../lib/dateFmt.js'
import { gitlabApi } from '../api.js'

// One merge request. The row opens it in GitLab.
function MergeRequest({ mr }) {
  return (
    <a className="line link-line" href={mr.webUrl} target="_blank" rel="noreferrer" title={mr.title}>
      <span className="row-text">
        <div>{mr.title}</div>
        <div className="list-sub">{mr.project} !{mr.iid} · {mr.author} → {mr.targetBranch}</div>
      </span>
      {mr.draft && <span className="tag">Draft</span>}
      {mr.updatedAt && <span className="line-note num" title="Last change">{fmtDateTime(mr.updatedAt)}</span>}
    </a>
  )
}

// The merge requests that match the search. The count shows the matches while something is searched for.
function MergeRequests({ title, total, items, query }) {
  const q = query.trim().toLowerCase()
  const shown = q ? items.filter((mr) => [mr.title, mr.project, mr.author, mr.targetBranch].some((v) => v.toLowerCase().includes(q))) : items
  return (
    <Panel title={<>{title}<span className="panel-count">{q ? `${shown.length} of ${total}` : total}</span></>}>
      {shown.length === 0 && <span className="text-secondary">{items.length === 0 ? 'None' : 'No matches'}</span>}
      <div className="lines one cards">{shown.map((mr) => <MergeRequest key={mr.id} mr={mr} />)}</div>
    </Panel>
  )
}

export default function GitLab() {
  const { data, error, reload } = useResource(() => gitlabApi.mergeRequests())
  const [busy, setBusy] = useState(false)
  const [query, setQuery] = useState('')

  // Refreshes every minute, the same interval as the top bar count. Also refreshes when the window comes back into view,
  // since timers are slowed while the window is hidden.
  useEffect(() => {
    const timer = setInterval(reload, 60000)
    const onVisible = () => { if (document.visibilityState === 'visible') reload() }
    document.addEventListener('visibilitychange', onVisible)
    return () => { clearInterval(timer); document.removeEventListener('visibilitychange', onVisible) }
  }, [reload])

  const refresh = async () => { setBusy(true); await reload(); setBusy(false) }

  if (!data) return <PagePending title="GitLab" label="the merge requests" error={error} onRetry={reload} />

  return (
    <PageShell title="GitLab" subtitle="Open merge requests. The token is read from the Vault entry named GitLab."
      nav={<SearchField value={query} onChange={setQuery} label="Search title, project, author or branch" />}
      actions={<button className="btn btn-ghost btn-icon" onClick={refresh} disabled={busy} title="Refresh" aria-label="Refresh"><RefreshCw /></button>}>
      <ErrorText message={error} className="mb-8" onRetry={refresh} />
      <div className="board wide">
        <MergeRequests title="Assigned to me" total={data.assignedTotal} items={data.assigned} query={query} />
        <MergeRequests title="All open" total={data.openTotal} items={data.open} query={query} />
      </div>
    </PageShell>
  )
}
