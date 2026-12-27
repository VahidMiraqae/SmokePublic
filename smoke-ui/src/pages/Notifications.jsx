import { Bell, X } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import EmptyState from '../components/EmptyState.jsx'
import PagePending from '../components/PagePending.jsx'
import { notificationsApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useResource } from '../lib/useResource.js'
import { usePollWhenVisible } from '../lib/usePolling.js'
import { fmtUtc } from '../lib/dateFmt.js'
import { askConfirm } from '../lib/confirm.js'

export default function Notifications() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const { data: items, setData: setItems, error, reload } = useResource(() => notificationsApi.list().then((r) => r.items))
  usePollWhenVisible(() => { if (!busy) reload() }, 10000)
  const clear = async () => {
    if (!(await askConfirm(`Clear all ${items.length} notifications? This cannot be undone.`, { action: 'Clear all' }))) return
    run(() => notificationsApi.clear(), { onSuccess: (r) => setItems(r.items) })
  }
  if (items === null) return <PagePending title="Notifications" label="notifications" error={error} onRetry={reload} />
  return (
    <PageShell title="Notifications" subtitle="Every toast Smoke has shown (latest 300)."
      actions={items.length > 0 && <button className="btn btn-secondary" onClick={clear} disabled={busy}>Clear all</button>}>
      <div className="list">
        {items.map((n) => (
          <div key={n.id} className="list-row">
            <div className="row-text">
              <div className="list-title">{n.title}</div>
              {n.body && <div className="list-sub" title={n.body}>{n.body}</div>}
            </div>
            <span className="row-status">{fmtUtc(n.timeUtc)}</span>
            <button className="btn btn-ghost btn-sm btn-icon" title="Remove" aria-label={`Remove ${n.title}`} disabled={busy}
              onClick={() => run(() => notificationsApi.remove(n.id), { onSuccess: (r) => setItems(r.items) })}><X /></button>
          </div>
        ))}
      </div>
      {items.length === 0 && <EmptyState icon={Bell} title="No notifications yet">Everything Smoke tells you with a toast is kept here.</EmptyState>}
    </PageShell>
  )
}
