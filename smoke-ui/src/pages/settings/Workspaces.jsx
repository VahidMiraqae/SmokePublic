import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { Cloud, HardDrive, Plus } from 'lucide-react'
import { workspacesApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import Panel from '../../components/Panel.jsx'
import ItemMenu from '../../components/ItemMenu.jsx'
import PagePending from '../../components/PagePending.jsx'
import { askConfirm } from '../../lib/confirm.js'

// Data workspaces: one list. Each is local data on this PC and, when linked, the same workspace on GitHub.
// Using a workspace switches to it and restarts Smoke. A workspace that exists only on GitHub is loaded first.
// Sizes of another workspace's stored items, shown next to what they are called. Same steps as the Disk page uses.
function size(bytes) {
  if (!bytes || bytes < 0) return '0 B'
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  let amount = bytes
  let unit = 0
  while (amount >= 1024 && unit < units.length - 1) { amount /= 1024; unit += 1 }
  return `${amount >= 100 || unit === 0 ? Math.round(amount) : amount.toFixed(1)} ${units[unit]}`
}

export default function Workspaces() {
  const toast = useToast()
  const [state, setState] = useState(null)
  const [loadError, setLoadError] = useState('')
  const [newName, setNewName] = useState('')
  const [editing, setEditing] = useState(null)
  const [editName, setEditName] = useState('')
  const [busy, setBusy] = useState(false)
  const [fromId, setFromId] = useState('')
  const [items, setItems] = useState(null) // what the chosen workspace holds, read when it is chosen
  const [picked, setPicked] = useState({})

  const load = () => workspacesApi.list().then((r) => { setState(r); setLoadError('') }).catch((e) => setLoadError(e.message))
  useEffect(() => { load() }, [])

  // Every action returns the whole list, so the page shows what the server now has.
  async function run(action, done) {
    if (busy) return
    setBusy(true)
    try {
      const next = await action()
      setState(next)
      // Tells the sidebar, which shows the active workspace name, that the list changed (rename, delete).
      window.dispatchEvent(new CustomEvent('workspaces-changed', { detail: next?.activeName ?? '' }))
      if (done) done()
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setBusy(false)
    }
  }

  function create(e) {
    e.preventDefault()
    run(() => workspacesApi.create(newName), () => setNewName(''))
  }

  function saveRename(w) {
    run(() => workspacesApi.rename(w, editName), () => setEditing(null))
  }

  async function remove(w) {
    const text = w.local && w.github
      ? `Delete "${w.name}" from GitHub and from this PC? Its data on this PC is deleted too.`
      : w.github
        ? `Delete "${w.name}" from GitHub? It disappears for every PC.`
        : `Delete "${w.name}" and its data on this PC? This cannot be undone.`
    if (!(await askConfirm(text, { action: 'Delete' }))) return
    run(() => workspacesApi.remove(w))
  }

  async function link(w, remoteId, target) {
    const text = remoteId
      ? `Merge "${w.name}" into "${target.name}" on GitHub? Notes and shortcuts are merged by id; other sections that differ on both sides are left for you to choose.`
      : `Create "${w.name}" on GitHub?`
    if (!(await askConfirm(text, { action: 'Connect', danger: false }))) return
    run(() => workspacesApi.link(w, remoteId), () => toast(`Connected "${w.name}" to GitHub.`, 'success'))
  }

  // Switching restarts Smoke, so the list is not refreshed afterwards.
  async function use(w) {
    const text = w.local
      ? `Switch to "${w.name}"? Smoke will restart to load its data.`
      : `Load "${w.name}" on this PC? Smoke will restart to load it.`
    if (!(await askConfirm(text, { action: 'Restart', danger: false }))) return
    setBusy(true)
    workspacesApi.use(w)
      .then(() => toast(`Restarting Smoke for "${w.name}"…`, 'success'))
      .catch((e) => { setBusy(false); toast(e.message, 'error') })
  }

  function loadTransfer(id) {
    setFromId(id)
    setItems(null)
    setPicked({})
    if (!id) return
    workspacesApi.transferItems(id).then((r) => setItems(r.items)).catch((e) => toast(e.message, 'error'))
  }

  // Bringing data in replaces what the workspace in use has, and Smoke restarts to read it, like switching does.
  async function transfer(move) {
    const keys = (items ?? []).filter((i) => picked[i.key]).map((i) => i.key)
    if (keys.length === 0) { toast('Choose what to copy.', 'error'); return }
    const from = state.items.find((w) => w.id === fromId)
    const text = move
      ? `Move ${keys.length} item(s) from "${from?.name}" to "${state.activeName}"? They are removed from "${from?.name}".`
      : `Copy ${keys.length} item(s) from "${from?.name}" into "${state.activeName}"? What is already there is replaced.`
    if (!(await askConfirm(`${text}${state.connected ? ' For items that sync, the next sync can push them to GitHub or replace them with what is there.' : ''} Smoke will restart to load them.`, { action: 'Continue', danger: false }))) return
    setBusy(true)
    workspacesApi.transfer(fromId, keys, move)
      .then(() => {
        toast(`Restarting Smoke with the ${move ? 'moved' : 'copied'} data…`, 'success')
        // The page normally goes away with the restart. If it does not, let the block be used again.
        setTimeout(() => { setBusy(false); setFromId(''); setItems(null); setPicked({}) }, 8000)
      })
      .catch((e) => { setBusy(false); toast(e.message, 'error') })
  }

  if (!state) return <PagePending title="Settings" label="the workspaces" error={loadError} onRetry={load} />

  // GitHub workspaces this PC has no local copy of: the ones an unlinked local workspace can merge into.
  const targets = state.items.filter((r) => !r.local && r.github)
  const anyPicked = Object.values(picked).some(Boolean)
  const others = state.items.filter((w) => w.local && !w.active)

  const menu = (w, key) => [
    { label: 'Rename', disabled: busy, onClick: () => { setEditing(key); setEditName(w.name) } },
    ...(w.local && !w.github && state.connected
      ? [{ label: 'Save to GitHub as new', disabled: busy, onClick: () => link(w, null) },
        ...targets.map((r) => ({ label: `Merge into ${r.name} on GitHub`, disabled: busy, onClick: () => link(w, r.remoteId, r) }))]
      : []),
  ]

  return (
    <div className="panels">
      <Panel title="Workspaces"
        info="Each workspace keeps its own notes, shortcuts, todos, vault and sync connection. Use one for home and another for work. The ones on GitHub are shared by every PC on the account."
        actions={
          <Link to="/backup" className="btn btn-ghost btn-sm" title={state.connected ? 'Open the sync settings' : 'Connect to keep workspaces on GitHub'}>
            <Cloud /> {state.connected ? state.login : 'Connect GitHub'}
          </Link>
        }>
        {state.githubError && <div className="text-error">GitHub: {state.githubError}</div>}
        <div className="panel-list">
          {state.items.map((w) => {
            const key = w.id ?? `remote-${w.remoteId}`
            const where = w.github ? (w.local ? 'On this PC and on GitHub' : 'Only on GitHub') : 'Only on this PC'
            if (editing === key) {
              return (
                <form key={key} className="panel-item" onSubmit={(e) => { e.preventDefault(); saveRename(w) }}>
                  <input value={editName} onChange={(e) => setEditName(e.target.value)} maxLength={50} autoFocus aria-label="Workspace name" />
                  <button className="btn btn-primary btn-sm" type="submit" disabled={busy}>Save</button>
                  <button className="btn btn-ghost btn-sm" type="button" onClick={() => setEditing(null)}>Cancel</button>
                </form>
              )
            }
            return (
              <div key={key} className="panel-item">
                <span className="panel-item-icons" title={where} role="img" aria-label={where}>
                  <HardDrive className={w.local ? '' : 'off'} /><Cloud className={w.github ? '' : 'off'} />
                </span>
                <span className="panel-item-name">{w.name}</span>
                {w.active
                  ? <span className="current-badge">In use</span>
                  : <button className="btn btn-secondary btn-sm" onClick={() => use(w)} disabled={busy} title="Smoke restarts">{w.local ? 'Use' : 'Load'}</button>}
                <ItemMenu item={{ kind: 'workspace', id: key, title: w.name }} extra={menu(w, key)} kebabClassName=""
                  onDelete={w.active || busy ? undefined : () => remove(w)} />
              </div>
            )
          })}
          <form className="panel-item" onSubmit={create}>
            <input value={newName} onChange={(e) => setNewName(e.target.value)} placeholder="New workspace" maxLength={50} aria-label="New workspace name" />
            <button className="btn btn-secondary btn-sm" type="submit" disabled={busy || !newName.trim()}><Plus /> Create</button>
          </form>
        </div>
      </Panel>

      {others.length > 0 && (
        <Panel title={`Bring data into ${state.activeName}`}
          info={<>Copied items replace what {state.activeName} has; moving also removes them from the other workspace. Smoke restarts to read the new data. If {state.activeName} syncs an item you copy in, the next sync can push it to GitHub or replace it with what is there.</>}
          actions={items?.length > 0 && (
            <>
              <button className="btn btn-ghost btn-sm" onClick={() => transfer(true)} disabled={busy || !anyPicked}>Move</button>
              <button className="btn btn-secondary btn-sm" onClick={() => transfer(false)} disabled={busy || !anyPicked}>Copy</button>
            </>
          )}>
          <select value={fromId} onChange={(e) => loadTransfer(e.target.value)} disabled={busy} aria-label="Bring from workspace">
            <option value="">From…</option>
            {others.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
          </select>
          {items?.length === 0 && <div className="hint">Neither workspace has stored data to move.</div>}
          {items?.length > 0 && (
            <div className="panel-list">
              {items.map((i) => (
                <label key={i.key} className="panel-item">
                  <input type="checkbox" checked={!!picked[i.key]} onChange={(e) => setPicked({ ...picked, [i.key]: e.target.checked })}
                    disabled={busy || !i.inSource} />
                  <span className="panel-item-name">{i.label}</span>
                  {i.inSource && i.inTarget && <span className="text-warning" style={{ fontSize: 12 }}>replaces</span>}
                  <span className="text-secondary nums">{i.inSource ? size(i.bytes) : 'none'}</span>
                </label>
              ))}
            </div>
          )}
        </Panel>
      )}
    </div>
  )
}
