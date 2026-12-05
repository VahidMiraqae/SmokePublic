import { useEffect, useState } from 'react'
import { FileText, FolderOpen, Globe, Pencil, Pin, PinOff, Plus, Search, SquareTerminal, Trash2 } from 'lucide-react'
import { shortcutsApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import PageHeader from '../components/PageHeader.jsx'
import { getTopbarIds, toggleTopbarId, onTopbarChanged } from '../lib/topbar.js'
import Dialog from '../components/Dialog.jsx'
import Loading from '../components/Loading.jsx'

const empty = { name: '', kind: 'open', target: '', args: '', color: '', folder: '' }

// Icon by what the shortcut opens: a link, a program, a file or a folder.
const KIND_ICONS = { web: Globe, command: SquareTerminal, file: FileText, folder: FolderOpen }

function kindOf(s) {
  if (s.kind === 'command') return 'command'
  if (/^https?:\/\//i.test(s.target)) return 'web'
  return /\.[^\\/]+$/.test(s.target) ? 'file' : 'folder'
}

function ShortcutIcon({ s }) {
  const [failed, setFailed] = useState(false)
  const kind = kindOf(s)
  if (kind === 'web' && !failed) {
    try {
      const src = `${new URL(s.target).origin}/favicon.ico`
      return <img src={src} alt="" onError={() => setFailed(true)} />
    } catch {
      // Not a parsable URL: fall back to the generic link icon.
    }
  }
  const Icon = KIND_ICONS[kind === 'web' ? 'web' : kind]
  return <Icon size={16} style={{ flex: '0 0 auto' }} />
}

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
    setForm({ name: s.name, kind: s.kind, target: s.target, args: s.args, color: s.color || '', folder: s.folder || '' })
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

  // Shortcuts without a folder come first, then folders in name order.
  const groups = []
  const byFolder = new Map()
  for (const s of shown) {
    const name = s.folder || ''
    if (!byFolder.has(name)) {
      const group = { name, items: [] }
      byFolder.set(name, group)
      groups.push(group)
    }
    byFolder.get(name).items.push(s)
  }
  groups.sort((a, b) => (a.name === '') - (b.name === '') || a.name.localeCompare(b.name))
  const folderNames = [...new Set(items.map((s) => s.folder).filter(Boolean))].sort()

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

      <div className="shortcut-groups">
        {groups.map((g) => (
          <section key={g.name} className="shortcut-card">
            {g.name && <div className="shortcut-card-title">{g.name}</div>}
            <div className="shortcut-chips">
              {g.items.map((s) => (
                <div
                  key={s.id}
                  className="shortcut-chip"
                  title={s.kind === 'command' ? `${s.target} ${s.args || ''}` : s.target}
                  onClick={() => run(() => shortcutsApi.run(s.id))}
                >
                  {s.color && <span className="shortcut-chip-dot" style={{ background: s.color }} />}
                  <ShortcutIcon s={s} />
                  <span className="shortcut-chip-name">{s.name}</span>
                  <span className="shortcut-chip-actions" onClick={(e) => e.stopPropagation()}>
                    <button className="btn btn-ghost btn-sm btn-icon" title={pinned.includes(s.id) ? 'Remove from dock' : 'Show in dock'} onClick={() => toggleTopbarId(s.id)}>
                      {pinned.includes(s.id) ? <PinOff /> : <Pin />}
                    </button>
                    <button className="btn btn-ghost btn-sm btn-icon" title="Edit" onClick={() => edit(s)}><Pencil /></button>
                    <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete" onClick={() => remove(s)}><Trash2 /></button>
                  </span>
                </div>
              ))}
            </div>
          </section>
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
            <label>Folder</label>
            <input className="input" list="shortcut-folders" placeholder="Optional" {...text('folder')} />
            <datalist id="shortcut-folders">
              {folderNames.map((f) => <option key={f} value={f} />)}
            </datalist>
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
