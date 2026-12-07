import { useEffect, useState } from 'react'
import { RotateCcw, Trash2 } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ListRow from '../components/ListRow.jsx'
import Loading from '../components/Loading.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { fmtDateTime } from '../lib/dateFmt.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import { mutateTodos } from '../lib/todoWatcher.js'
import { trashApi } from '../api.js'

const SNIPPETS_KEY = 'smoke.snippets' // the key the Snippets page saves to
const BANK_CARDS_KEY = 'smoke.bankCards' // the key the Bank cards page saves to
const KIND = { note: 'Note', shortcut: 'Shortcut', secret: 'Secret', snippet: 'Snippet', todo: 'Todo', bankCard: 'Bank card' }

export default function Trash() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [items, setItems] = useState(null)

  useEffect(() => { trashApi.list().then((r) => setItems(r.items)).catch((e) => toast(e.message, 'error')) }, [toast])

  // Notes, shortcuts and secrets are restored by the server. Snippets, todos and bank cards live in the page data, so they are
  // put back here first, and only then removed from the trash. Both steps repeat safely: an item already there is not added twice.
  async function restore(entry) {
    if (entry.kind === 'snippet') {
      const list = kvGet(SNIPPETS_KEY, [])
      if (!list.some((s) => s.id === entry.item.id)) kvSet(SNIPPETS_KEY, [...list, entry.item])
      return trashApi.remove(entry.id)
    }
    if (entry.kind === 'bankCard') {
      const list = kvGet(BANK_CARDS_KEY, [])
      if (!list.some((c) => c.id === entry.item.id)) kvSet(BANK_CARDS_KEY, [...list, entry.item])
      return trashApi.remove(entry.id)
    }
    if (entry.kind === 'todo') {
      await mutateTodos((all) => (all.some((t) => t.id === entry.item.id) ? all : [...all, entry.item]))
      return trashApi.remove(entry.id)
    }
    return trashApi.restore(entry.id)
  }

  const discard = (entry) => {
    if (!confirm(`Delete "${entry.label}" for good? This cannot be undone.`)) return
    run(() => trashApi.remove(entry.id), { onSuccess: (r) => setItems(r.items) })
  }

  const empty = () => {
    const n = items.length
    if (!confirm(`Delete all ${n} item${n === 1 ? '' : 's'} in the trash for good? This cannot be undone.`)) return
    run(() => trashApi.empty(), { onSuccess: (r) => setItems(r.items) })
  }

  if (!items) return <Loading label="trash" />

  return (
    <PageShell
        title="Trash"
        subtitle="Deleted notes, shortcuts, secrets, snippets and todos. Restore an item, or empty the trash to delete them for good."
        actions={items.length > 0 && <button className="btn btn-ghost" disabled={busy} onClick={empty}><Trash2 /> Empty trash</button>}
      >
      <div className="list">
        {items.map((e) => (
          <ListRow
            key={e.id}
            actionsAlways
            leading={
              <div style={{ minWidth: 0 }}>
                <div style={{ fontWeight: 500, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{e.label || '(no name)'}</div>
                <div className="text-secondary" style={{ fontSize: 12 }}>{KIND[e.kind] ?? e.kind} · deleted {fmtDateTime(e.deletedUtc)}</div>
              </div>
            }
            actions={
              <>
                <button className="btn btn-ghost btn-sm" disabled={busy} onClick={() => run(() => restore(e), { onSuccess: (r) => setItems(r.items) })}>
                  <RotateCcw /> Restore
                </button>
                <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete for good" disabled={busy} onClick={() => discard(e)}><Trash2 /></button>
              </>
            }
          />
        ))}
      </div>
      {items.length === 0 && <p className="text-secondary">The trash is empty.</p>}
    </PageShell>
  )
}
