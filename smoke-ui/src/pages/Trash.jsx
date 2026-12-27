import { RotateCcw, Trash2 } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ListRow from '../components/ListRow.jsx'
import EmptyState from '../components/EmptyState.jsx'
import PagePending from '../components/PagePending.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { fmtDateTime } from '../lib/dateFmt.js'
import { useResource } from '../lib/useResource.js'
import { kvUpdate } from '../lib/serverStore.js'
import { mutateTodos } from '../lib/todoWatcher.js'
import { trashApi } from '../api.js'
import { askConfirm } from '../lib/confirm.js'

const SNIPPETS_KEY = 'smoke.snippets' // the key the Snippets page saves to
const BANK_CARDS_KEY = 'smoke.bankCards' // the key the Bank cards page saves to
const KIND = { note: 'Note', shortcut: 'Shortcut', secret: 'Secret', snippet: 'Snippet', todo: 'Todo', bankCard: 'Bank card' }

export default function Trash() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const { data: items, setData: setItems, error, reload } = useResource(() => trashApi.list().then((r) => r.items))

  // Notes, shortcuts and secrets are restored by the server. Snippets, todos and bank cards live in the page data, so they are
  // put back here first, and only once that save is confirmed removed from the trash; otherwise a failed save would lose the
  // item for good. Both steps repeat safely: an item already there is not added twice.
  async function restore(entry) {
    const putBack = (all) => (all.some((x) => x.id === entry.item.id) ? all : [...all, entry.item])
    const key = { snippet: SNIPPETS_KEY, bankCard: BANK_CARDS_KEY }[entry.kind]
    if (key) await kvUpdate(key, putBack, [])
    else if (entry.kind === 'todo') await mutateTodos(putBack)
    if (key || entry.kind === 'todo') return trashApi.remove(entry.id)
    return trashApi.restore(entry.id)
  }

  const discard = async (entry) => {
    if (!(await askConfirm(`Delete "${entry.label}" for good? This cannot be undone.`, { action: 'Delete for good' }))) return
    run(() => trashApi.remove(entry.id), { onSuccess: (r) => setItems(r.items) })
  }

  const empty = async () => {
    const n = items.length
    if (!(await askConfirm(`Delete all ${n} item${n === 1 ? '' : 's'} in the trash for good? This cannot be undone.`, { action: 'Empty trash' }))) return
    run(() => trashApi.empty(), { onSuccess: (r) => setItems(r.items) })
  }

  if (!items) return <PagePending title="Trash" label="the trash" error={error} onRetry={reload} />

  return (
    <PageShell
        title="Trash"
        subtitle="Restore what you deleted, or empty the trash to delete it for good."
        actions={items.length > 0 && <button className="btn btn-ghost" disabled={busy} onClick={empty}><Trash2 /> Empty trash</button>}
      >
      <div className="list">
        {items.map((e) => (
          <ListRow
            key={e.id}
            actionsAlways
            leading={
              <div className="row-text">
                <div className="list-title">{e.label || '(no name)'}</div>
                <div className="list-sub">{KIND[e.kind] ?? e.kind} · deleted {fmtDateTime(e.deletedUtc)}</div>
              </div>
            }
            actions={
              <>
                <button className="btn btn-ghost btn-sm" disabled={busy} onClick={() => run(() => restore(e), { onSuccess: (r) => { setItems(r.items); toast(`"${e.label || '(no name)'}" restored`, 'success') } })}>
                  <RotateCcw /> Restore
                </button>
                <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete for good" aria-label={`Delete ${e.label} for good`} disabled={busy} onClick={() => discard(e)}><Trash2 /></button>
              </>
            }
          />
        ))}
      </div>
      {items.length === 0 && <EmptyState icon={Trash2} title="The trash is empty">Deleted notes, shortcuts, secrets, snippets, todos and bank cards wait here until you empty it.</EmptyState>}
    </PageShell>
  )
}
