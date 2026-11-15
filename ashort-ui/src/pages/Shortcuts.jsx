import { useEffect, useState } from 'react'
import { Pencil, Trash2 } from 'lucide-react'
import { shortcutsApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import PageHeader from '../components/PageHeader.jsx'
import Loading from '../components/Loading.jsx'

const empty = { name: '', kind: 'open', target: '', args: '' }

export default function Shortcuts() {
  const [items, setItems] = useState(null)
  const [form, setForm] = useState(empty)
  const [editingId, setEditingId] = useState(null)
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  useEffect(() => {
    shortcutsApi.list().then((r) => setItems(r.shortcuts)).catch((e) => toast(e.message, 'error'))
  }, [toast])

  const text = (key) => ({ value: form[key], onChange: (e) => setForm((f) => ({ ...f, [key]: e.target.value })) })

  const save = () => run(
    () => (editingId ? shortcutsApi.update(editingId, form) : shortcutsApi.add(form)),
    { onSuccess: (r) => { setItems(r.shortcuts); setForm(empty); setEditingId(null) } },
  )

  const edit = (s) => {
    setEditingId(s.id)
    setForm({ name: s.name, kind: s.kind, target: s.target, args: s.args })
  }

  const remove = (id) => run(() => shortcutsApi.remove(id), {
    onSuccess: (r) => {
      setItems(r.shortcuts)
      if (editingId === id) { setEditingId(null); setForm(empty) }
    },
  })

  if (items === null) return <Loading label="shortcuts" />

  return (
    <>
      <PageHeader title="Shortcuts" subtitle="One-click launchers for folders, files, links and programs." />

      <div className="section">
        <div className="flex gap-6 wrap">
          {items.map((s) => (
            <span key={s.id} className="flex gap-6 items-center">
              <button className="btn btn-secondary" title={s.target} onClick={() => run(() => shortcutsApi.run(s.id))}>
                {s.name}
              </button>
              <button className="btn btn-secondary btn-sm btn-icon" title="Edit" onClick={() => edit(s)}><Pencil /></button>
              <button className="btn btn-secondary btn-sm btn-icon" title="Delete" onClick={() => remove(s.id)}><Trash2 /></button>
            </span>
          ))}
          {items.length === 0 && <p className="text-secondary">No shortcuts yet. Add one below.</p>}
        </div>
      </div>

      <div className="section">
        <h2 className="section-title">{editingId ? 'Edit shortcut' : 'New shortcut'}</h2>
        <div className="grid-2">
          <div className="field">
            <label>Name</label>
            <input className="input" {...text('name')} />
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
          {form.kind === 'command' && (
            <div className="field">
              <label>Arguments</label>
              <input className="input" spellCheck={false} {...text('args')} />
            </div>
          )}
        </div>
        <div className="flex gap-6 mt-8">
          <button className="btn btn-primary" onClick={save} disabled={busy || !form.name.trim() || !form.target.trim()}>
            {editingId ? 'Save' : 'Add'}
          </button>
          {editingId && (
            <button className="btn btn-secondary" onClick={() => { setEditingId(null); setForm(empty) }}>Cancel</button>
          )}
        </div>
      </div>
    </>
  )
}
