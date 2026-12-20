import { useEffect, useState } from 'react'
import { FolderPlus, Plus, Search } from 'lucide-react'
import { shortcutsApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useShortcutRun } from '../lib/runShortcut.js'
import PageShell from '../components/PageShell.jsx'
import ResizablePage from '../components/ResizablePage.jsx'
import { getDockDisplay, getDockIds, getTopbarAlign, getTopbarIds, onTopbarChanged, setDockDisplay, setTopbarAlign, toggleDockId, toggleTopbarId } from '../lib/topbar.js'
import Dialog from '../components/Dialog.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import Loading from '../components/Loading.jsx'
import ShortcutIcon from '../components/ShortcutIcon.jsx'

const empty = { name: '', kind: 'open', target: '', args: '', color: '', folder: '', prompt: '' }

export default function Shortcuts() {
  const [items, setItems] = useState(null)
  const [folders, setFolders] = useState([])
  const [form, setForm] = useState(empty)
  const [editingId, setEditingId] = useState(null)
  const [open, setOpen] = useState(false)
  const [folderOpen, setFolderOpen] = useState(false)
  const [folderName, setFolderName] = useState('')
  const [query, setQuery] = useState('')
  const [pinned, setPinned] = useState(getTopbarIds)
  const [dockPinned, setDockPinned] = useState(getDockIds)
  const [dockDisplay, setDockDisplayState] = useState(getDockDisplay)
  const [align, setAlign] = useState(getTopbarAlign)
  useEffect(() => onTopbarChanged(() => { setPinned(getTopbarIds()); setDockPinned(getDockIds()); setDockDisplayState(getDockDisplay()); setAlign(getTopbarAlign()) }), [])
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const runShortcut = useShortcutRun()

  useEffect(() => {
    reload()
  }, []) // eslint-disable-line react-hooks/exhaustive-deps

  // Every change answers with the full list and folder names, so both are refreshed together.
  function applyList(r) {
    setItems(r.shortcuts)
    setFolders(r.folders)
  }

  // Reads the list again: a move takes an item out of this workspace.
  function reload() {
    shortcutsApi.list().then(applyList).catch((e) => toast(e.message, 'error'))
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
    setForm({ name: s.name, kind: s.kind, target: s.target, args: s.args, color: s.color || '', folder: s.folder || '', prompt: s.prompt || '' })
  }

  const remove = (s) => {
    if (!confirm(`Move shortcut "${s.name}" to the trash?`)) return
    run(() => shortcutsApi.remove(s.id), { onSuccess: applyList })
  }

  const saveFolder = () => run(() => shortcutsApi.addFolder(folderName), {
    onSuccess: (r) => { applyList(r); setFolderOpen(false); setFolderName('') },
  })

  const removeFolder = (name) => {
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
        <span className="text-secondary">of the top bar</span>
      </div>

      <div className="shortcut-settings">
        <label htmlFor="dock-display">Dock shows</label>
        <select id="dock-display" className="input" value={dockDisplay} onChange={(e) => setDockDisplay(e.target.value)}>
          <option value="icon">Icons only</option>
          <option value="both">Icons and names</option>
          <option value="name">Names only</option>
        </select>
        <span className="text-secondary">for the shortcuts pinned to the dock</span>
      </div>

      <div className="shortcut-groups">
        {groups.map((g) => (
          <section key={g.name} className="shortcut-card">
            {g.name && (
              <div className="shortcut-card-head">
                <div className="shortcut-card-title">{g.name}</div>
                <ItemMenu item={{ kind: 'folder', id: g.name, title: g.name }}
                  className="shortcut-chip-actions" kebabClassName="shortcut-folder-kebab"
                  deleteLabel="Delete folder" onChanged={reload} onDelete={() => removeFolder(g.name)} />
              </div>
            )}
            <div className="shortcut-chips">
              {g.items.map((s) => (
                <div
                  key={s.id}
                  className="shortcut-chip"
                  title={s.kind === 'command' ? `${s.target} ${s.args || ''}` : s.target}
                  onClick={() => runShortcut(s)}
                >
                  {s.color && <span className="shortcut-chip-dot" style={{ background: s.color }} />}
                  <ShortcutIcon s={s} />
                  <span className="shortcut-chip-name">{s.name}</span>
                  {s.readOnly && <span className="shared-tag" title="Another machine shared this read-only">read-only</span>}
                  {s.sharedFrom && <span className="shared-tag" title={`This came from ${s.sharedFrom}`}>from {s.sharedFrom}</span>}
                  <ItemMenu
                    item={{ kind: 'shortcut', id: s.id, title: s.name }}
                    className="shortcut-chip-actions" kebabClassName="shortcut-chip-kebab"
                    extra={[
                      // This pins to the strip of chips under the window title, not to the dock.
                      { label: pinned.includes(s.id) ? 'Remove from top bar' : 'Show in top bar', onClick: () => toggleTopbarId(s.id) },
                      // The dock is the window that stays on top of everything else.
                      { label: dockPinned.includes(s.id) ? 'Remove from dock' : 'Show in dock', onClick: () => toggleDockId(s.id) },
                      // A shortcut another machine shared read-only cannot be changed or deleted here.
                      !s.readOnly && { label: 'Edit', onClick: () => edit(s) },
                    ]}
                    onChanged={reload}
                    onDelete={s.readOnly ? undefined : () => remove(s)}
                  />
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
              <option value="powershell">Run PowerShell command</option>
            </select>
          </div>
          <div className="field">
            <label>{form.kind === 'command' ? 'Program' : form.kind === 'powershell' ? 'PowerShell command' : 'Path or link'}</label>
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
          {(form.kind === 'command' || form.kind === 'powershell') && (
            <div className="field">
              <label>Ask for a value before running</label>
              <input className="input" placeholder={'Optional. Put {input} where the value goes'} {...text('prompt')} />
              <span className="text-secondary">
                Smoke asks this question when the shortcut is clicked, and puts what you type where {'{input}'} sits.
              </span>
            </div>
          )}
        </Dialog>
      )}
      </PageShell>
    </ResizablePage>
  )
}
