import { useEffect, useRef, useState } from 'react'
import { NavLink, useOutletContext } from 'react-router-dom'
import { Bug, GitBranch } from 'lucide-react'
import { homeLink, navGroups, topbarSections } from '../sections.js'
import UpdatesSection from '../updates/UpdatesSection.jsx'
import { startupApi, smokeApi, syncApi, workspacesApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { sectionKey } from '../lib/lanNav.js'
import PageShell from '../components/PageShell.jsx'
import Loading from '../components/Loading.jsx'

const TABS = [
  { key: 'general', label: 'General' },
  { key: 'workspaces', label: 'Workspaces' },
  { key: 'integrations', label: 'Integrations' },
]

// Shows how to connect Claude Code to Smoke's MCP endpoint. Smoke is local, so no token is needed.
function ClaudeCodeSetup() {
  return (
    <section className="settings-section">
      <h2>Claude Code</h2>
      <div className="hint">Run this in a terminal to let Claude Code report its usage to Smoke. Smoke must be running.</div>
      <code style={{ userSelect: 'all' }}>claude mcp add --transport http smoke http://localhost:5253/mcp</code>
    </section>
  )
}

// Workspaces in the GitHub repository of the connected account. Load and create restart Smoke into the one chosen.
function GitHubWorkspaces({ onChange }) {
  const toast = useToast()
  const [sync, setSync] = useState(null)
  const [remote, setRemote] = useState(null)
  const [newName, setNewName] = useState('')
  const [busy, setBusy] = useState(false)

  const refreshRemote = () => syncApi.workspaces().then((r) => setRemote(r.items)).catch((e) => toast(e.message, 'error'))

  useEffect(() => {
    syncApi.status().then(setSync).catch((e) => toast(e.message, 'error'))
  }, [])

  useEffect(() => {
    if (sync?.connected) refreshRemote()
  }, [sync?.connected])

  // A change that does not restart Smoke: refresh this list, the sync status and the local list.
  const afterAction = (promise, done) => {
    setBusy(true)
    promise
      .then(async () => {
        setSync(await syncApi.status())
        await refreshRemote()
        onChange()
        if (done) toast(done, 'success')
      })
      .catch((e) => toast(e.message, 'error'))
      .finally(() => setBusy(false))
  }

  // Loading or creating a workspace restarts Smoke into it.
  const restartInto = (promise, message) => {
    setBusy(true)
    promise.then(() => toast(message, 'success')).catch((e) => { setBusy(false); toast(e.message, 'error') })
  }

  const loadWs = (w) => restartInto(syncApi.loadWorkspace(w.id), `Restarting Smoke for "${w.name}"…`)
  const createWs = () => restartInto(syncApi.createWorkspace(newName.trim()), `Restarting Smoke for "${newName.trim()}"…`)
  const publishWs = () => afterAction(
    syncApi.publishWorkspace(newName.trim()).then(() => setNewName('')),
    'Published this workspace to GitHub.',
  )
  const renameWs = (w) => {
    const name = window.prompt('New name for this workspace on GitHub', w.name)
    if (!name || name.trim() === w.name) return
    afterAction(syncApi.renameWorkspace(w.id, name.trim()), 'Renamed.')
  }
  const deleteWs = (w) => {
    if (!window.confirm(`Delete "${w.name}" from GitHub? It disappears for every PC, and its data on this PC is deleted too.`)) return
    afterAction(syncApi.deleteWorkspace(w.id), 'Deleted from GitHub and this PC.')
  }

  if (!sync?.connected) return null

  return (
    <section className="settings-section">
      <h2>Workspaces on GitHub</h2>
      <div className="hint">
        Shared by every PC connected to {sync.repo}. Load one to use it on this PC.
        {!sync.linked && ' This workspace is not linked yet: load one, or publish this one as a new workspace.'}
      </div>

      {remote && remote.map((w) => (
        <div key={w.id} className="flex gap-8 items-center">
          <span style={{ minWidth: 160 }}>{w.name}{w.active ? ' (used on this PC)' : ''}</span>
          {!w.active && <button className="btn btn-sm" onClick={() => loadWs(w)} disabled={busy}>{w.loaded ? 'Open' : 'Load'}</button>}
          <button className="btn btn-ghost btn-sm" onClick={() => renameWs(w)} disabled={busy}>Rename</button>
          {!w.active && <button className="btn btn-ghost btn-sm" onClick={() => deleteWs(w)} disabled={busy}>Delete</button>}
        </div>
      ))}
      {remote && remote.length === 0 && <div className="hint">No workspaces on GitHub yet.</div>}

      <form className="flex gap-8 items-center" onSubmit={(e) => { e.preventDefault(); createWs() }}>
        <input value={newName} onChange={(e) => setNewName(e.target.value)} placeholder="Workspace name" maxLength={50} aria-label="GitHub workspace name" />
        <button className="btn btn-sm" type="submit" disabled={busy || !newName.trim()}>Create and load</button>
        {!sync.linked && (
          <button className="btn btn-sm" type="button" disabled={busy || !newName.trim()} onClick={publishWs}>Publish this workspace</button>
        )}
      </form>
    </section>
  )
}

// Data workspaces: separate sets of Smoke data. Switching saves the choice and restarts Smoke.
function WorkspacesSection() {
  const toast = useToast()
  const [state, setState] = useState(null)
  const [newName, setNewName] = useState('')
  const [editing, setEditing] = useState(null)
  const [editName, setEditName] = useState('')
  const [busy, setBusy] = useState(false)

  const reload = () => workspacesApi.list().then(setState).catch((e) => toast(e.message, 'error'))

  useEffect(() => {
    reload()
  }, [])

  async function run(action, done) {
    if (busy) return
    setBusy(true)
    try {
      const r = await action()
      if (r) setState(r)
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

  function saveRename(id) {
    run(() => workspacesApi.rename(id, editName), () => setEditing(null))
  }

  function remove(w) {
    if (!window.confirm(`Delete the workspace "${w.name}" and all its data on this PC? This cannot be undone.`)) return
    run(() => workspacesApi.remove(w.id))
  }

  function use(w) {
    if (!window.confirm(`Switch to "${w.name}"? Smoke will restart to load its data.`)) return
    run(() => workspacesApi.activate(w.id), () => toast(`Restarting Smoke for "${w.name}"…`))
  }

  if (!state) return <Loading label="workspaces" />

  return (
    <>
    <section className="settings-section">
      <h2>Data workspaces</h2>
      <div className="hint">
        Each workspace keeps its own notes, shortcuts, todos, vault, and sync connection. Use one for home and another for work.
        Active now: <strong>{state.activeName}</strong>.
      </div>

      {state.items.map((w) => {
        const active = w.id === state.active
        const isDefault = w.id === 'default'
        return (
          <div key={w.id} className="flex gap-8 items-center">
            {editing === w.id ? (
              <form className="flex gap-8 items-center" onSubmit={(e) => { e.preventDefault(); saveRename(w.id) }}>
                <input value={editName} onChange={(e) => setEditName(e.target.value)} maxLength={50} autoFocus aria-label="Workspace name" />
                <button className="btn btn-sm" type="submit" disabled={busy}>Save</button>
                <button className="btn btn-ghost btn-sm" type="button" onClick={() => setEditing(null)}>Cancel</button>
              </form>
            ) : (
              <>
                <span style={{ minWidth: 160 }}>{w.name}{active ? ' (active)' : ''}</span>
                {!active && <button className="btn btn-sm" onClick={() => use(w)} disabled={busy}>Use</button>}
                {!isDefault && (
                  <button className="btn btn-ghost btn-sm" onClick={() => { setEditing(w.id); setEditName(w.name) }} disabled={busy}>Rename</button>
                )}
                {!isDefault && !active && (
                  <button className="btn btn-ghost btn-sm" onClick={() => remove(w)} disabled={busy}>Delete</button>
                )}
              </>
            )}
          </div>
        )
      })}

      <form className="flex gap-8 items-center" onSubmit={create}>
        <input value={newName} onChange={(e) => setNewName(e.target.value)} placeholder="New workspace name" maxLength={50} aria-label="New workspace name" />
        <button className="btn btn-sm" type="submit" disabled={busy || !newName.trim()}>Create</button>
      </form>
    </section>
    <GitHubWorkspaces onChange={reload} />
    </>
  )
}

// Every section in one list. Left panel shows it in the sidebar; Dock shows its notifications in the top bar.
// Only sections with a dock owner can use the dock.
function SectionsSection({ hiddenNav, toggleNavShown, topbarMuted, toggleTopbarNotify, topbarBusy, loading }) {
  const dockOwner = Object.fromEntries(topbarSections.map((s) => [s.to, s.owner]))
  const rows = [homeLink, ...navGroups.flatMap((g) => g.links)]

  return (
    <section className="settings-section">
      <h2>Sections</h2>
      <div className="section-cards">
        {rows.map((link) => {
          const Icon = link.icon
          const owner = dockOwner[link.to]
          return (
            <div key={link.to} className="section-card">
              <div className="section-card-icon">{Icon && <Icon />}</div>
              <div className="section-card-body">
                <NavLink to={link.to} className="section-card-name">{link.label}</NavLink>
              <div className="section-card-toggles">
                <label className="flex gap-6 items-center">
                  <input
                    type="checkbox"
                    checked={!hiddenNav.includes(sectionKey(link.to))}
                    onChange={(e) => toggleNavShown(sectionKey(link.to), e.target.checked)}
                  />
                  Panel
                </label>
                <label className="flex gap-6 items-center">
                  <input
                    type="checkbox"
                    checked={!!owner && !topbarMuted.includes(owner)}
                    disabled={!owner || loading || topbarBusy}
                    onChange={(e) => toggleTopbarNotify(owner, e.target.checked)}
                  />
                  Dock
                </label>
              </div>
              </div>
            </div>
          )
        })}
      </div>
    </section>
  )
}

export default function Settings() {
  const { hiddenNav, toggleNavShown } = useOutletContext()
  const [tab, setTab] = useState('general')
  const [loading, setLoading] = useState(true)
  const [startup, setStartup] = useState(false)
  const [startupBusy, setStartupBusy] = useState(false)
  const [topbarMuted, setTopbarMuted] = useState([])
  const topbarBusyRef = useRef(false)
  const [topbarBusy, setTopbarBusy] = useState(false)
  const toast = useToast()

  useEffect(() => {
    Promise.all([
      startupApi.getStartup().then((r) => setStartup(r.enabled)).catch(() => {}),
      smokeApi.getTopbarNotify().then((r) => setTopbarMuted(r.muted)).catch(() => {}),
    ]).finally(() => setLoading(false))
  }, [])

  async function toggleStartup(enabled) {
    if (startupBusy) return
    setStartupBusy(true)
    setStartup(enabled)
    try {
      const r = await startupApi.setStartup(enabled)
      setStartup(r.enabled)
      toast(enabled ? 'Smoke will run at startup.' : 'Smoke will not run at startup.')
    } catch (e) {
      setStartup(!enabled)
      toast(e.message, 'error')
    } finally {
      setStartupBusy(false)
    }
  }

  async function toggleTopbarNotify(owner, enabled) {
    if (topbarBusyRef.current) return
    topbarBusyRef.current = true
    setTopbarBusy(true)
    const before = topbarMuted
    setTopbarMuted(enabled ? before.filter((o) => o !== owner) : [...before, owner])
    try {
      const r = await smokeApi.setTopbarNotify(owner, enabled)
      setTopbarMuted(r.muted)
    } catch (e) {
      setTopbarMuted(before)
      toast(e.message, 'error')
    } finally {
      topbarBusyRef.current = false
      setTopbarBusy(false)
    }
  }

  return (
    <PageShell
      title="Settings"
      subtitle="How Smoke starts and what it shows."
      sections={TABS.map((t) => ({ key: t.key, label: t.label }))}
      activeSection={tab}
      onSectionChange={setTab}
      width={{ storageKey: 'pages.width.settings', defaultWidth: 640 }}
    >
    <div className="settings-page">
      {loading && <Loading label="settings" />}

      {tab === 'general' && (
        <>
          <section className="settings-section">
            <div className="flex gap-12 items-center" style={{ flexWrap: 'wrap' }}>
              <label className="flex gap-8 items-center">
                <input
                  type="checkbox"
                  checked={startup}
                  disabled={startupBusy || loading}
                  onChange={(e) => toggleStartup(e.target.checked)}
                />
                Run at startup
              </label>
              <a href="https://github.com/VahidMiraqae/SmokePublic" target="_blank" rel="noreferrer" className="flex gap-6 items-center">
                <GitBranch />GitHub repo
              </a>
              <a href="https://github.com/VahidMiraqae/SmokePublic/issues/new" target="_blank" rel="noreferrer" className="flex gap-6 items-center">
                <Bug />Report issue
              </a>
            </div>
          </section>

          <SectionsSection
            hiddenNav={hiddenNav}
            toggleNavShown={toggleNavShown}
            topbarMuted={topbarMuted}
            toggleTopbarNotify={toggleTopbarNotify}
            topbarBusy={topbarBusy}
            loading={loading}
          />

        </>
      )}

      {tab === 'general' && <UpdatesSection />}

      {tab === 'workspaces' && <WorkspacesSection />}

      {tab === 'integrations' && <ClaudeCodeSetup />}
    </div>
    </PageShell>
  )
}
