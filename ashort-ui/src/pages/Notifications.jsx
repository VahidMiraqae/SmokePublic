import { useCallback, useEffect, useState } from 'react'
import { Trash2 } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import Loading from '../components/Loading.jsx'
import { notificationsApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { usePollWhenVisible } from '../lib/usePolling.js'

export default function Notifications() {
  const toast = useToast()
  const [items, setItems] = useState(null)
  const load = useCallback(
    () => notificationsApi.list().then((r) => setItems(r.items)).catch((e) => toast(e.message, 'error')),
    [toast],
  )
  useEffect(() => { load() }, [load])
  usePollWhenVisible(load, 10000)
  if (items === null) return <Loading label="notifications" />
  return (
    <>
      <PageHeader title="Notifications" subtitle="Every toast AShort has shown (latest 300)."
        actions={items.length > 0 && <button className="btn btn-secondary" onClick={() => notificationsApi.clear().then((r) => setItems(r.items))}>Clear all</button>} />
      {items.map((n) => (
        <div key={n.id} className="flex gap-8 items-center" style={{ padding: '8px 0', borderBottom: '1px solid var(--border)' }}>
          <div style={{ flex: 1, minWidth: 0 }}>
            <div style={{ fontWeight: 500 }}>{n.title}</div>
            {n.body && <div className="text-secondary" style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{n.body}</div>}
          </div>
          <span className="text-secondary" style={{ fontSize: 12 }}>{new Date(n.timeUtc + (n.timeUtc.endsWith('Z') ? '' : 'Z')).toLocaleString()}</span>
          <button className="btn btn-ghost btn-sm btn-icon btn-danger" onClick={() => notificationsApi.remove(n.id).then((r) => setItems(r.items))}><Trash2 /></button>
        </div>
      ))}
      {items.length === 0 && <p className="text-secondary">No notifications yet.</p>}
    </>
  )
}
