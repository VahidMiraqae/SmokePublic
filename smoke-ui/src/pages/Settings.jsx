import { useEffect, useRef, useState } from 'react'
import { NavLink, useOutletContext } from 'react-router-dom'
import { Bug, GitBranch } from 'lucide-react'
import { homeLink, navGroups, topbarSections } from '../sections.js'
import { startupApi, smokeApi, workspacesApi } from '../api.js'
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

// Data workspaces: separate sets of Smoke data. Switching saves the choice and restarts Smoke.
function WorkspacesSection() {
  const toast = useToast()
  const [state, setState] = useState(null)
  const [newName, setNewName] = useState('')
  const [editing, setEditing] = useState(null)
  const [editName, setEditName] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    workspacesApi.list().then(setState).catch((e) => toast(e.message, 'error'))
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
  const { update, setUpdate, hiddenNav, toggleNavShown } = useOutletContext()
  const [tab, setTab] = useState('general')
  const [loading, setLoading] = useState(true)
  const [startup, setStartup] = useState(false)
  const [startupBusy, setStartupBusy] = useState(false)
  const [topbarMuted, setTopbarMuted] = useState([])
  const topbarBusyRef = useRef(false)
  const [topbarBusy, setTopbarBusy] = useState(false)
  const [checkingUpdate, setCheckingUpdate] = useState(false)
  const [installingUpdate, setInstallingUpdate] = useState(false)
  const [updateNote, setUpdateNote] = useState('')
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

  async function checkForUpdate() {
    setCheckingUpdate(true)
    setUpdateNote('')
    try {
      setUpdate(await smokeApi.getUpdate(true))
    } catch (e) {
      setUpdateNote(e.message)
    } finally {
      setCheckingUpdate(false)
    }
  }

  async function installUpdate() {
    if (installingUpdate) return
    setInstallingUpdate(true)
    setUpdateNote('')
    try {
      const r = await smokeApi.installUpdate()
      setUpdateNote(`Smoke ${r.version} is installed and Smoke is restarting. If this page does not reconnect, reload it.`)
    } catch (e) {
      setUpdateNote(e.message)
      setInstallingUpdate(false)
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

          <section className="settings-section">
            <h2>Updates</h2>
            <div className="flex gap-8 items-center">
              <span>
                {update?.available
                  ? `Smoke ${update.latest} is available (you have ${update.current}).`
                  : update?.failed ? 'Could not read update status.'
                  : update ? `Smoke ${update.current} is up to date.` : 'Checking for updates…'}
              </span>
              {update?.available ? (
                <button className="btn btn-primary btn-sm" onClick={installUpdate} disabled={installingUpdate}>
                  {installingUpdate ? 'Installing…' : `Update to ${update.latest}`}
                </button>
              ) : (
                <button className="btn btn-secondary btn-sm" onClick={checkForUpdate} disabled={checkingUpdate}>
                  {checkingUpdate ? 'Checking…' : 'Check for updates'}
                </button>
              )}
            </div>
            {updateNote && <div className="hint">{updateNote}</div>}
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

      {tab === 'workspaces' && <WorkspacesSection />}

      {tab === 'integrations' && <ClaudeCodeSetup />}
    </div>
    </PageShell>
  )
}
