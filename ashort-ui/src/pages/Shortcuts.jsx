import { useEffect, useState } from 'react'
import { Pencil, Pin, PinOff, Plus, Search, Trash2 } from 'lucide-react'
import { shortcutsApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import PageHeader from '../components/PageHeader.jsx'
import { getTopbarIds, toggleTopbarId, onTopbarChanged } from '../lib/topbar.js'
import Dialog from '../components/Dialog.jsx'
import ListRow from '../components/ListRow.jsx'
import Loading from '../components/Loading.jsx'

const empty = { name: '', kind: 'open', target: '', args: '', color: '' }

export default function Shortcuts() {
  const [items, setItems] = useState(null)
  const [form, setForm] = useState(empty)
  const [editingId, setEditingId] = useState(null)
  const [open, setOpen] = useState(false)
  const [query, setQuery] = useState('')
  const [pinned, setPinned] = useState(getTopbarIds)
  useEffect(() => onTopbarChanged(() => setPinned(getTopbarIds())), [])
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  useEffect(() => {
    shortcutsApi.list().then((r) => setItems(r.shortcuts)).catch((e) => toast(e.message, 'error'))
  }, [toast])

  const text = (key) => ({ value: form[key], onChange: (e) => setForm((f) => ({ ...f, [key]: e.target.value })) })

  const save = () => run(
    () => (editingId ? shortcutsApi.update(editingId, form) : shortcutsApi.add(form)),
    { onSuccess: (r) => { setItems(r.shortcuts); closeDialog() } },
  )

  const closeDialog = () => { setOpen(false); setEditingId(null); setForm(empty) }

  const edit = (s) => {
    setOpen(true)
    setEditingId(s.id)
    setForm({ name: s.name, kind: s.kind, target: s.target, args: s.args, color: s.color || '' })
  }

  const remove = (s) => {
    if (!confirm(`Move shortcut "${s.name}" to the trash?`)) return
    run(() => shortcutsApi.remove(s.id), {
      onSuccess: (r) => {
        setItems(r.shortcuts)
      },
    })
  }

  const q = query.trim().toLowerCase()
  const shown = q && items
    ? items.filter((s) => `${s.name} ${s.target} ${s.args || ''}`.toLowerCase().includes(q))
    : items

  if (items === null) return <Loading label="shortcuts" />

  return (
    <>
      <PageHeader
        title="Shortcuts"
        subtitle="One-click launchers for folders, files, links and programs."
        actions={<button className="btn btn-primary" onClick={() => setOpen(true)}><Plus /> Add shortcut</button>}
      />

      <div className="flex gap-6 items-center" style={{ marginBottom: 12 }}>
        <Search size={16} />
        <input className="input" placeholder="Search shortcuts" value={query} style={{ flex: 1 }}
          onChange={(e) => setQuery(e.target.value)} />
      </div>

      <div className="list">
        {shown.map((s) => (
          <ListRow
            key={s.id}
            style={{ cursor: 'pointer' }}
            onClick={() => run(() => shortcutsApi.run(s.id))}
            leading={
              <div style={{ minWidth: 0 }}>
                <div style={{ fontWeight: 500, display: 'flex', alignItems: 'center', gap: 8 }}>
                  {s.color && <span style={{ width: 10, height: 10, borderRadius: '50%', background: s.color, flex: '0 0 auto' }} />}
                  {s.name}
                </div>
                <div className="text-secondary" style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                  {s.kind === 'command' ? `${s.target} ${s.args || ''}` : s.target}
                </div>
              </div>
            }
            actions={
              <>
                <button className="btn btn-ghost btn-sm btn-icon" title={pinned.includes(s.id) ? 'Remove from top bar' : 'Show in top bar'} onClick={() => toggleTopbarId(s.id)}>
                  {pinned.includes(s.id) ? <PinOff /> : <Pin />}
                </button>
                <button className="btn btn-ghost btn-sm btn-icon" title="Edit" onClick={() => edit(s)}><Pencil /></button>
                <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete" onClick={() => remove(s)}><Trash2 /></button>
              </>
            }
          />
        ))}
        {shown.length === 0 && (
          <p className="text-secondary">{q ? 'No matching shortcuts.' : 'No shortcuts yet. Use “Add shortcut”.'}</p>
        )}
      </div>

      {open && (
        <Dialog
          title={editingId ? 'Edit shortcut' : 'New shortcut'}
          onClose={closeDialog}
          footer={
            <>
              <button className="btn btn-secondary" onClick={closeDialog}>Cancel</button>
              <button className="btn btn-primary" onClick={save} disabled={busy || !form.name.trim() || !form.target.trim()}>
                {editingId ? 'Save' : 'Add'}
              </button>
            </>
          }
        >
          <div className="field">
            <label>Name</label>
            <input className="input" autoFocus {...text('name')} />
          </div>
          <div className="field">
            <label>Type</label>
            <select className="input" {...text('kind')}>
              <option value="open">Open folder, file or link</option>
              <option value="command">Run program</option>
            </select>
          </div>
          <div className="field">
            <label>{form.kind === 'command' ? 'Program' : 'Path or link'}</label>
            <input className="input" spellCheck={false} {...text('target')} />
          </div>
          <div className="field">
            <label>Color</label>
            <div className="flex gap-6 items-center">
              <input type="color" value={form.color || '#6b7280'} onChange={(e) => setForm((f) => ({ ...f, color: e.target.value }))} />
              {form.color && <button type="button" className="btn btn-ghost btn-sm" onClick={() => setForm((f) => ({ ...f, color: '' }))}>Clear</button>}
            </div>
          </div>
          {form.kind === 'command' && (
            <div className="field">
              <label>Arguments</label>
              <input className="input" spellCheck={false} {...text('args')} />
            </div>
          )}
        </Dialog>
      )}
    </>
  )
}
