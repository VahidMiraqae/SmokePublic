import { useEffect, useState } from 'react'
import { FileText, FolderOpen, FolderPlus, Globe, MoreVertical, Plus, Search, SquareTerminal } from 'lucide-react'
import { shortcutsApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import PageShell from '../components/PageShell.jsx'
import ResizablePage from '../components/ResizablePage.jsx'
import { getTopbarAlign, getTopbarIds, setTopbarAlign, toggleTopbarId, onTopbarChanged } from '../lib/topbar.js'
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

// Menu under a kebab button. A transparent backdrop closes it on any click outside.
function Dropdown({ onClose, children }) {
  return (
    <>
      <div className="menu-backdrop" onMouseDown={onClose} onContextMenu={(e) => { e.preventDefault(); onClose() }} />
      <div className="menu shortcut-menu">{children}</div>
    </>
  )
}

export default function Shortcuts() {
  const [items, setItems] = useState(null)
  const [folders, setFolders] = useState([])
  const [form, setForm] = useState(empty)
  const [editingId, setEditingId] = useState(null)
  const [open, setOpen] = useState(false)
  const [folderOpen, setFolderOpen] = useState(false)
  const [folderName, setFolderName] = useState('')
  const [menu, setMenu] = useState(null) // "s:<id>" for a shortcut's menu, "f:<name>" for a folder's
  const [query, setQuery] = useState('')
  const [pinned, setPinned] = useState(getTopbarIds)
  const [align, setAlign] = useState(getTopbarAlign)
  useEffect(() => onTopbarChanged(() => { setPinned(getTopbarIds()); setAlign(getTopbarAlign()) }), [])
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  useEffect(() => {
    shortcutsApi.list().then(applyList).catch((e) => toast(e.message, 'error'))
  }, [toast])

  // Every change answers with the full list and folder names, so both are refreshed together.
  function applyList(r) {
    setItems(r.shortcuts)
    setFolders(r.folders)
  }

  const text = (key) => ({ value: form[key], onChange: (e) => setForm((f) => ({ ...f, [key]: e.target.value })) })

  const save = () => run(
    () => (editingId ? shortcutsApi.update(editingId, form) : shortcutsApi.add(form)),
    { onSuccess: (r) => { applyList(r); closeDialog() } },
  )

  const closeDialog = () => { setOpen(false); setEditingId(null); setForm(empty) }

  const edit = (s) => {
    setOpen(true)
    setEditingId(s.id)
    setForm({ name: s.name, kind: s.kind, target: s.target, args: s.args, color: s.color || '', folder: s.folder || '' })
  }

  const remove = (s) => {
    if (!confirm(`Move shortcut "${s.name}" to the trash?`)) return
    run(() => shortcutsApi.remove(s.id), { onSuccess: applyList })
  }

  const saveFolder = () => run(() => shortcutsApi.addFolder(folderName), {
    onSuccess: (r) => { applyList(r); setFolderOpen(false); setFolderName('') },
  })

  const removeFolder = (name) => {
    setMenu(null)
    if (!confirm(`Delete folder "${name}"? Its shortcuts stay and move out of it.`)) return
    run(() => shortcutsApi.removeFolder(name), { onSuccess: applyList })
  }

  const q = query.trim().toLowerCase()
  const shown = q && items
    ? items.filter((s) => `${s.name} ${s.target} ${s.args || ''}`.toLowerCase().includes(q))
    : items

  if (items === null) return <Loading label="shortcuts" />

  // Shortcuts outside any folder come first, then folders in name order. Empty folders show only when not searching.
  const byFolder = new Map([['', { name: '', items: [] }]])
  for (const f of q ? [] : folders) byFolder.set(f, { name: f, items: [] })
  for (const s of shown) {
    const name = s.folder || ''
    if (!byFolder.has(name)) byFolder.set(name, { name, items: [] })
    byFolder.get(name).items.push(s)
  }
  const groups = [...byFolder.values()]
    .filter((g) => g.name || g.items.length > 0)
    .sort((a, b) => (b.name === '') - (a.name === '') || a.name.localeCompare(b.name))

  return (
    <ResizablePage storageKey="pages.width.shortcuts" defaultWidth={720}>
      <PageShell
        title="Shortcuts"
        subtitle="One-click launchers for folders, files, links and programs."
        actions={
          <>
            <button className="btn btn-secondary" onClick={() => setFolderOpen(true)}><FolderPlus /> New folder</button>
            <button className="btn btn-primary" onClick={() => setOpen(true)}><Plus /> Add shortcut</button>
          </>
        }
      >

      <div className="flex gap-6 items-center" style={{ marginBottom: 12 }}>
        <Search size={16} />
        <input className="input" placeholder="Search shortcuts" value={query} style={{ flex: 1 }}
          onChange={(e) => setQuery(e.target.value)} />
      </div>

      <div className="shortcut-settings">
        <label htmlFor="topbar-align">Pinned shortcuts</label>
        <select id="topbar-align" className="input" value={align} onChange={(e) => setTopbarAlign(e.target.value)}>
          <option value="left">Left</option>
          <option value="center">Center</option>
          <option value="right">Right</option>
        </select>
        <span className="text-secondary">of the dock</span>
      </div>

      <div className="shortcut-groups">
        {groups.map((g) => (
          <section key={g.name} className="shortcut-card">
            {g.name && (
              <div className="shortcut-card-head">
                <div className="shortcut-card-title">{g.name}</div>
                <span className="shortcut-chip-actions">
                  <button className={`btn btn-ghost btn-sm btn-icon shortcut-folder-kebab${menu === `f:${g.name}` ? ' open' : ''}`}
                    title="Folder options" onClick={() => setMenu(menu === `f:${g.name}` ? null : `f:${g.name}`)}>
                    <MoreVertical />
                  </button>
                  {menu === `f:${g.name}` && (
                    <Dropdown onClose={() => setMenu(null)}>
                      <button className="menu-item danger" onClick={() => removeFolder(g.name)}>Delete folder</button>
                    </Dropdown>
                  )}
                </span>
              </div>
            )}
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
                    <button className={`btn btn-ghost btn-sm btn-icon shortcut-chip-kebab${menu === `s:${s.id}` ? ' open' : ''}`}
                      title="More" onClick={() => setMenu(menu === `s:${s.id}` ? null : `s:${s.id}`)}>
                      <MoreVertical />
                    </button>
                    {menu === `s:${s.id}` && (
                      <Dropdown onClose={() => setMenu(null)}>
                        <button className="menu-item" onClick={() => { setMenu(null); toggleTopbarId(s.id) }}>
                          {pinned.includes(s.id) ? 'Remove from dock' : 'Show in dock'}
                        </button>
                        <button className="menu-item" onClick={() => { setMenu(null); edit(s) }}>Edit</button>
                        <button className="menu-item danger" onClick={() => { setMenu(null); remove(s) }}>Delete</button>
                      </Dropdown>
                    )}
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

      {folderOpen && (
        <Dialog
          title="New folder"
          onClose={() => setFolderOpen(false)}
          footer={
            <>
              <button className="btn btn-secondary" onClick={() => setFolderOpen(false)}>Cancel</button>
              <button className="btn btn-primary" onClick={saveFolder} disabled={busy || !folderName.trim()}>Create</button>
            </>
          }
        >
          <div className="field">
            <label>Name</label>
            <input className="input" autoFocus value={folderName} onChange={(e) => setFolderName(e.target.value)} />
          </div>
        </Dialog>
      )}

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
              {folders.map((f) => <option key={f} value={f} />)}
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
      </PageShell>
    </ResizablePage>
  )
}
