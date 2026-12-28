import { useState } from 'react'
import { Plus, Copy, Eye, EyeOff, KeyRound, Pencil, Trash2 } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import PagePending from '../components/PagePending.jsx'
import Dialog from '../components/Dialog.jsx'
import EmptyState from '../components/EmptyState.jsx'
import Field from '../components/Field.jsx'
import SearchField from '../components/SearchField.jsx'
import { vaultApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useResource } from '../lib/useResource.js'
import { askConfirm } from '../lib/confirm.js'

const empty = { name: '', username: '', url: '', notes: '', secret: '' }

export default function Vault() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const { data: items, setData: setItems, error, reload } = useResource(() => vaultApi.list().then((r) => r.items))
  const [q, setQ] = useState('')
  const [form, setForm] = useState(null)
  const [editId, setEditId] = useState(null)
  const [shown, setShown] = useState({})

  const hide = (id) => setShown((s) => { const n = { ...s }; delete n[id]; return n })
  const close = () => { setForm(null); setEditId(null) }
  const save = () => run(() => (editId ? vaultApi.update(editId, form) : vaultApi.add(form)), {
    // A revealed secret may just have been replaced, so it is hidden instead of showing the old one.
    onSuccess: (r) => { setItems(r.items); if (editId) hide(editId); close() },
  })
  const remove = async (item) => {
    if (!(await askConfirm(`Move secret "${item.name}" to the trash?`, { action: 'Move to trash' }))) return
    await run(() => vaultApi.remove(item.id), { onSuccess: (r) => { setItems(r.items); hide(item.id) } })
  }
  const copy = (i) => run(() => vaultApi.copy(i.id), { onSuccess: () => toast(`"${i.name}" copied`, 'success') })
  const reveal = (id) => (shown[id] !== undefined
    ? hide(id)
    : run(() => vaultApi.secret(id), { onSuccess: (r) => setShown((s) => ({ ...s, [id]: r.secret })) }))
  const f = (k) => ({ value: form[k], onChange: (e) => setForm({ ...form, [k]: e.target.value }) })

  if (items === null) return <PagePending title="Vault" label="the vault" error={error} onRetry={reload} />
  const needle = q.trim().toLowerCase()
  const visible = items.filter((i) => !needle || `${i.name} ${i.username} ${i.url}`.toLowerCase().includes(needle))
  const add = <button className="btn btn-primary" onClick={() => setForm(empty)}><Plus /> Add secret</button>
  return (
    <PageShell title="Vault" subtitle="Passwords and tokens, encrypted on this PC with your Windows account."
      actions={items.length > 0 && add}>
      {items.length > 0 && <div className="toolbar"><SearchField value={q} onChange={setQ} label="Search secrets" /></div>}
      <div className="card-grid">
        {visible.map((i) => {
          const open = shown[i.id] !== undefined
          return (
            <div key={i.id} className="card">
              <div className="row-text">
                <div className="list-title">{i.name}</div>
                <div className="list-sub">{[i.username, i.url].filter(Boolean).join(' · ')}</div>
              </div>
              {open && <code className="secret-value">{shown[i.id] || '(empty)'}</code>}
              <div className="card-actions">
                <button className="btn btn-secondary btn-sm" onClick={() => copy(i)} disabled={busy}><Copy /> Copy</button>
                <button className="btn btn-ghost btn-sm btn-icon" title={open ? 'Hide' : 'Show'} aria-label={open ? `Hide ${i.name}` : `Show ${i.name}`} aria-pressed={open} onClick={() => reveal(i.id)}>{open ? <EyeOff /> : <Eye />}</button>
                <button className="btn btn-ghost btn-sm btn-icon" title="Edit" aria-label={`Edit ${i.name}`} onClick={() => { setEditId(i.id); setForm({ ...empty, name: i.name, username: i.username, url: i.url, notes: i.notes }) }}><Pencil /></button>
                <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Move to trash" aria-label={`Move ${i.name} to the trash`} onClick={() => remove(i)} disabled={busy}><Trash2 /></button>
              </div>
            </div>
          )
        })}
      </div>
      {items.length === 0 && <EmptyState icon={KeyRound} title="No secrets yet" action={add}>Passwords and tokens you add here are encrypted for your Windows account.</EmptyState>}
      {items.length > 0 && visible.length === 0 && <EmptyState title="No matching secrets" />}
      {form && (
        <Dialog title={editId ? 'Edit secret' : 'New secret'} onClose={close} guard
          footer={<><button className="btn btn-secondary" onClick={close}>Cancel</button>
            <button className="btn btn-primary" onClick={save} disabled={busy || !form.name.trim() || (!editId && !form.secret)}>Save</button></>}>
          <Field label="Name"><input autoFocus {...f('name')} /></Field>
          <Field label="Username"><input autoComplete="off" {...f('username')} /></Field>
          <Field label="URL"><input {...f('url')} /></Field>
          <Field label="Secret" note={editId ? 'Leave empty to keep the current one.' : undefined}><input type="password" autoComplete="new-password" {...f('secret')} /></Field>
          <Field label="Notes"><textarea rows={3} {...f('notes')} /></Field>
        </Dialog>
      )}
    </PageShell>
  )
}
