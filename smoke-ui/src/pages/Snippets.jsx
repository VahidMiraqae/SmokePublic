import { useState } from 'react'
import { Copy, Plus, Search } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ResizablePage from '../components/ResizablePage.jsx'
import Dialog from '../components/Dialog.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import { trashApi } from '../api.js'
import ItemMenu from '../components/ItemMenu.jsx'

const KEY = 'smoke.snippets'
const empty = { name: '', tags: '', text: '' }
const uid = () => Math.random().toString(36).slice(2, 10)

export default function Snippets() {
  const toast = useToast()
  const [list, setList] = useState(() => kvGet(KEY, []))
  const [q, setQ] = useState('')
  const [form, setForm] = useState(null)
  const [editId, setEditId] = useState(null)

  const commit = (next) => { setList(next); kvSet(KEY, next) }
  const { busy, run } = useAsyncAction(toast)
  const close = () => { setForm(null); setEditId(null) }
  const save = () => {
    const item = { id: editId || uid(), ...form, name: form.name.trim() }
    commit(editId ? list.map((s) => (s.id === editId ? item : s)) : [...list, item])
    close()
  }
  const copy = (s) => navigator.clipboard.writeText(s.text).then(() => toast('Copied', 'success'), (e) => toast(`Copy failed: ${e.message}`, 'error'))
  // A move to another workspace takes the row out once the copy has landed, so it does not ask again.
  const remove = async (s, viaMove) => {
    if (!viaMove && !confirm(`Move snippet "${s.name}" to the trash?`)) return
    await run(() => trashApi.add([{ kind: 'snippet', label: s.name, item: s }]), {
      onSuccess: () => commit(list.filter((x) => x.id !== s.id)),
      onError: (e) => toast(`Not moved to the trash: ${e.message}`, 'error'),
    })
  }

  const needle = q.trim().toLowerCase()
  const shown = list
    .filter((s) => !needle || `${s.name} ${s.tags} ${s.text}`.toLowerCase().includes(needle))
    .sort((a, b) => a.name.localeCompare(b.name))
  const f = (k) => ({ value: form[k], onChange: (e) => setForm({ ...form, [k]: e.target.value }) })

  return (
    <ResizablePage storageKey="pages.width.snippets" defaultWidth={720}>
      <PageShell title="Snippets" subtitle="Reusable commands and text. Click one to copy it."
        actions={<button className="btn btn-primary" onClick={() => setForm(empty)}><Plus /> Add snippet</button>}>
      <div className="flex gap-6 items-center" style={{ marginBottom: 12 }}>
        <Search size={16} />
        <input className="input" style={{ flex: 1 }} placeholder="Search snippets" value={q} onChange={(e) => setQ(e.target.value)} />
      </div>
      {shown.map((s) => (
        <div key={s.id} className="flex gap-8 items-center" onClick={() => copy(s)}
          style={{ padding: '8px 0', borderBottom: '1px solid var(--border)', cursor: 'pointer' }}>
          <div style={{ flex: 1, minWidth: 0 }}>
            <div style={{ fontWeight: 500 }}>{s.name} {s.tags && <span className="text-secondary" style={{ fontSize: 12, fontWeight: 400 }}>{s.tags}</span>}</div>
            <div className="text-secondary" style={{ fontFamily: 'monospace', fontSize: 12, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{s.text}</div>
          </div>
          <button className="btn btn-ghost btn-sm btn-icon" title="Copy" onClick={(e) => { e.stopPropagation(); copy(s) }}><Copy /></button>
          <ItemMenu item={{ kind: 'snippet', id: s.id, title: s.name }}
            extra={[{ label: 'Edit', onClick: () => { setEditId(s.id); setForm({ name: s.name, tags: s.tags, text: s.text }) } }]}
            onDelete={({ viaMove } = {}) => remove(s, viaMove)} />
        </div>
      ))}
      {shown.length === 0 && <p className="text-secondary">{needle ? 'No matching snippets.' : 'No snippets yet.'}</p>}
      {form && (
        <Dialog title={editId ? 'Edit snippet' : 'New snippet'} onClose={close}
          footer={<><button className="btn btn-secondary" onClick={close}>Cancel</button>
            <button className="btn btn-primary" onClick={save} disabled={!form.name.trim() || !form.text.trim()}>Save</button></>}>
          <div className="field"><label>Name</label><input className="input" autoFocus {...f('name')} /></div>
          <div className="field"><label>Tags</label><input className="input" placeholder="git, docker" {...f('tags')} /></div>
          <div className="field"><label>Text</label><textarea className="input" rows={8} spellCheck={false} style={{ fontFamily: 'monospace' }} {...f('text')} /></div>
        </Dialog>
      )}
      </PageShell>
    </ResizablePage>
  )
}
