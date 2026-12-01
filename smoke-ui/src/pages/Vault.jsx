import { useEffect, useState } from 'react'
import { Plus, Copy, Eye, Pencil, Trash2 } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import Dialog from '../components/Dialog.jsx'
import Loading from '../components/Loading.jsx'
import { vaultApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'

const empty = { name: '', username: '', url: '', notes: '', secret: '' }
const card = { border: '1px solid var(--border)', borderRadius: 8, padding: 14, background: 'var(--surface)' }
const grid = { display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))', gap: 12 }

export default function Vault() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [items, setItems] = useState(null)
  const [form, setForm] = useState(null)
  const [editId, setEditId] = useState(null)
  const [shown, setShown] = useState({})
  useEffect(() => { vaultApi.list().then((r) => setItems(r.items)).catch((e) => toast(e.message, 'error')) }, [toast])

  const close = () => { setForm(null); setEditId(null) }
  const save = () => run(() => (editId ? vaultApi.update(editId, form) : vaultApi.add(form)), {
    onSuccess: (r) => { setItems(r.items); close() },
  })
  const remove = async (item) => {
    if (!confirm(`Move secret "${item.name}" to the trash?`)) return
    await run(() => vaultApi.remove(item.id), { onSuccess: (r) => setItems(r.items) })
  }
  const copy = (id) => run(() => vaultApi.copy(id), { onSuccess: () => toast('Copied', 'success') })
  const reveal = async (id) => {
    if (shown[id] !== undefined) return setShown((s) => { const n = { ...s }; delete n[id]; return n })
    await run(() => vaultApi.secret(id), { onSuccess: (r) => setShown((s) => ({ ...s, [id]: r.secret })) })
  }
  const f = (k) => ({ value: form[k], onChange: (e) => setForm({ ...form, [k]: e.target.value }) })

  if (items === null) return <Loading label="vault" />
  return (
    <>
      <PageHeader title="Vault" subtitle="Passwords and tokens, encrypted on this PC with your Windows account."
        actions={<button className="btn btn-primary" onClick={() => setForm(empty)}><Plus /> Add secret</button>} />
      <div style={grid}>
        {items.map((i) => (
          <div key={i.id} style={{ ...card, display: 'flex', flexDirection: 'column', gap: 8 }}>
            <div style={{ fontWeight: 500, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{i.name}</div>
            <div className="text-secondary" style={{ fontSize: 12, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{[i.username, i.url].filter(Boolean).join(' · ')}</div>
            {shown[i.id] !== undefined && <code style={{ wordBreak: 'break-all' }}>{shown[i.id] || '(empty)'}</code>}
            <div className="flex gap-6 items-center" style={{ marginTop: 'auto' }}>
              <button className="btn btn-ghost btn-sm btn-icon" title="Copy secret" onClick={() => copy(i.id)} disabled={busy}><Copy /></button>
              <button className="btn btn-ghost btn-sm btn-icon" title="Show / hide" onClick={() => reveal(i.id)}><Eye /></button>
              <button className="btn btn-ghost btn-sm btn-icon" title="Edit" onClick={() => { setEditId(i.id); setForm({ ...empty, name: i.name, username: i.username, url: i.url, notes: i.notes }) }}><Pencil /></button>
              <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete" onClick={() => remove(i)} disabled={busy}><Trash2 /></button>
            </div>
          </div>
        ))}
      </div>
      {items.length === 0 && <p className="text-secondary">No secrets yet.</p>}
      {form && (
        <Dialog title={editId ? 'Edit secret' : 'New secret'} onClose={close}
          footer={<><button className="btn btn-secondary" onClick={close}>Cancel</button>
            <button className="btn btn-primary" onClick={save} disabled={busy || !form.name.trim() || (!editId && !form.secret)}>Save</button></>}>
          <div className="field"><label>Name</label><input className="input" autoFocus {...f('name')} /></div>
          <div className="field"><label>Username</label><input className="input" {...f('username')} /></div>
          <div className="field"><label>URL</label><input className="input" {...f('url')} /></div>
          <div className="field"><label>Secret{editId ? ' (leave empty to keep current)' : ''}</label><input className="input" type="password" autoComplete="new-password" {...f('secret')} /></div>
          <div className="field"><label>Notes</label><textarea className="input" rows={3} {...f('notes')} /></div>
        </Dialog>
      )}
    </>
  )
}
