import { Fragment, useEffect, useMemo, useRef, useState } from 'react'
import { NavLink, useOutletContext } from 'react-router-dom'
import { barItems, homeLink, navGroups } from '../sections.js'
import BarClock from '../components/BarClock.jsx'
import { getClock, setClock } from '../lib/barClock.js'
import { DATES, readClock, TIMES } from '../lib/clockText.js'
import { notifyTopbarChanged } from '../lib/topbar.js'
import UpdatesSection from '../updates/UpdatesSection.jsx'
import { startupApi, smokeApi, workspacesApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { sectionKey } from '../lib/lanNav.js'
import PageShell from '../components/PageShell.jsx'
import Loading from '../components/Loading.jsx'
import PagePending from '../components/PagePending.jsx'
import { askConfirm } from '../lib/confirm.js'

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

function WorkspacesSection() {
  const toast = useToast()
  const [state, setState] = useState(null)
  const [loadError, setLoadError] = useState('')
  const [newName, setNewName] = useState('')
  const [editing, setEditing] = useState(null)
  const [editName, setEditName] = useState('')
  const [linkTo, setLinkTo] = useState({})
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
    if (!(await askConfirm(`${text} Smoke will restart to load them.`, { action: 'Continue', danger: false }))) return
    setBusy(true)
    workspacesApi.transfer(fromId, keys, move)
      .then(() => {
        toast(`Restarting Smoke with the ${move ? 'moved' : 'copied'} data…`, 'success')
        // The page normally goes away with the restart. If it does not, let the block be used again.
        setTimeout(() => { setBusy(false); setFromId(''); setItems(null); setPicked({}) }, 8000)
      })
      .catch((e) => { setBusy(false); toast(e.message, 'error') })
  }

  if (!state) return <PagePending title="Settings" label="the settings" error={loadError} onRetry={load} />

  // GitHub workspaces this PC has no local copy of: the ones an unlinked local workspace can merge into.
  const targets = state.items.filter((r) => !r.local && r.github)
  const status = state.connected
    ? `Connected to GitHub as ${state.login}. Workspaces linked to GitHub are shared by every PC on this account.`
    : 'Not connected to GitHub. Connect on the Backup page to keep workspaces on GitHub.'

  return (
    <section className="settings-section">
      <h2>Data workspaces</h2>
      <div className="hint">
        Each workspace keeps its own notes, shortcuts, todos, vault, and sync connection. Use one for home and another for work.
        Active now: <strong>{state.activeName}</strong>. {status}
      </div>
      {state.githubError && <div className="hint">GitHub: {state.githubError}</div>}

      {state.items.map((w) => {
        const key = w.id ?? `remote-${w.remoteId}`
        const where = w.github ? (w.local ? 'On GitHub' : 'GitHub only') : state.connected ? 'Not on GitHub' : 'This PC only'
        return (
          <div key={key} className="flex gap-8 items-center">
            {editing === key ? (
              <form className="flex gap-8 items-center" onSubmit={(e) => { e.preventDefault(); saveRename(w) }}>
                <input value={editName} onChange={(e) => setEditName(e.target.value)} maxLength={50} autoFocus aria-label="Workspace name" />
                <button className="btn btn-sm" type="submit" disabled={busy}>Save</button>
                <button className="btn btn-ghost btn-sm" type="button" onClick={() => setEditing(null)}>Cancel</button>
              </form>
            ) : (
              <>
                <span style={{ minWidth: 160 }}>{w.name}</span>
                <span className="text-secondary">{w.active ? `Active · ${where}` : where}</span>
                {!w.active && <button className="btn btn-sm" onClick={() => use(w)} disabled={busy}>{w.local ? 'Use' : 'Load'}</button>}
                <button className="btn btn-ghost btn-sm" onClick={() => { setEditing(key); setEditName(w.name) }} disabled={busy}>Rename</button>
                {w.local && !w.github && state.connected && (
                  <>
                    <select value={linkTo[key] ?? ''} onChange={(e) => setLinkTo({ ...linkTo, [key]: e.target.value })} disabled={busy} aria-label="GitHub workspace">
                      <option value="">Save as a new GitHub workspace</option>
                      {targets.map((r) => <option key={r.remoteId} value={r.remoteId}>Merge into {r.name}</option>)}
                    </select>
                    <button className="btn btn-ghost btn-sm" onClick={() => { const id = linkTo[key] || null; link(w, id, targets.find((r) => r.remoteId === id)) }} disabled={busy}>Save to GitHub</button>
                  </>
                )}
                {!w.active && (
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

      <div className="transfer-block">
        <div className="hint">
          To bring data from another workspace into <strong>{state.activeName}</strong>, choose that workspace and what to copy.
          Copied items replace what {state.activeName} has; moving also removes them from the other workspace. Smoke restarts so its pages read the new data.
          If {state.activeName} syncs an item you copy in, the next sync can push it to GitHub or replace it with what is there.
        </div>
        <select value={fromId} onChange={(e) => loadTransfer(e.target.value)} disabled={busy} aria-label="Copy from workspace">
          <option value="">Copy from…</option>
          {state.items.filter((w) => w.local && !w.active).map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
        </select>
        {items?.length === 0 && <div className="hint">Neither workspace has stored data to move.</div>}
        {items?.length > 0 && (
          <div className="transfer-items">
            {items.map((i) => (
              <label key={i.key} className="transfer-item">
                <input type="checkbox" checked={!!picked[i.key]} onChange={(e) => setPicked({ ...picked, [i.key]: e.target.checked })}
                  disabled={busy || !i.inSource} />
                <span>{i.label}</span>
                <span className="text-secondary">
                  {i.inSource ? size(i.bytes) : 'not in that workspace'}{i.inTarget ? ' · replaces what is here' : ''}
                </span>
              </label>
            ))}
            <div className="flex gap-8">
              <button className="btn btn-sm" onClick={() => transfer(false)} disabled={busy}>Copy</button>
              <button className="btn btn-ghost btn-sm" onClick={() => transfer(true)} disabled={busy}>Move</button>
            </div>
          </div>
        )}
      </div>
    </section>
  )
}

// What the top bar (the strip in this window) and the dock (the small window that stays on top) show, each with its
// own switch. Icons hidden one at a time (right-click in the dock) are listed below.
function BarsSection({ strip, muted, toggle, hidden, toggleIcon, busy }) {
  const [clock, setClockState] = useState(getClock)
  const zones = useMemo(() => Intl.supportedValuesOf?.('timeZone') ?? [], [])
  const change = (patch) => {
    const next = readClock({ ...clock, ...patch })
    setClockState(next)
    setClock(next)
  }
  const options = (map, other) => Object.entries(map).filter(([k]) => k !== 'none' || other !== 'none')
    .map(([k, v]) => <option key={k} value={k}>{v.label}</option>)

  return (
    <section className="settings-section">
      <h2>Top bar and dock</h2>
      <div className="hint">The top bar is the strip at the top of this window. The dock is the small bar that stays on top of other windows.</div>
      <div className="bar-items">
        <span /><span className="hint">Top bar</span><span className="hint">Dock</span>
        {barItems.map((item) => (
          <Fragment key={item.owner}>
            <span>{item.label}</span>
            <input type="checkbox" aria-label={`${item.label} in the top bar`} checked={strip.includes(item.owner)}
              disabled={busy} onChange={(e) => toggle('strip', item.owner, e.target.checked)} />
            <input type="checkbox" aria-label={`${item.label} in the dock`} checked={!muted.includes(item.owner)}
              disabled={busy} onChange={(e) => toggle('dock', item.owner, e.target.checked)} />
          </Fragment>
        ))}
      </div>
      <div className="bar-clock">
        <span>Date and time</span>
        <select className="input" aria-label="Date" value={clock.date} onChange={(e) => change({ date: e.target.value })}>{options(DATES, clock.time)}</select>
        <select className="input" aria-label="Time" value={clock.time} onChange={(e) => change({ time: e.target.value })}>{options(TIMES, clock.date)}</select>
        <select className="input" aria-label="Region" value={clock.zone} onChange={(e) => change({ zone: e.target.value })}>
          <option value="">This PC's region</option>
          {zones.map((z) => <option key={z} value={z}>{z.replaceAll('_', ' ')}</option>)}
        </select>
        <BarClock settings={clock} className="hint" />
      </div>
      {hidden.length > 0 && (
        <div className="section-hidden-icons">
          <div className="hint">Hidden in the dock. Right-click an icon in the dock to hide one, Show gives it back.</div>
          {hidden.map((h) => (
            <div key={h.key} className="flex gap-8 items-center">
              <span>{h.label}</span>
              <button className="btn btn-sm" onClick={() => toggleIcon(h.key, true)} disabled={busy}>Show</button>
            </div>
          ))}
        </div>
      )}
    </section>
  )
}

// Every section in one list. Panel shows it in the sidebar.
function SectionsSection({ hiddenNav, toggleNavShown }) {
  const rows = [homeLink, ...navGroups.flatMap((g) => g.links)]

  return (
    <section className="settings-section">
      <h2>Sections</h2>
      <div className="section-cards">
        {rows.map((link) => {
          const Icon = link.icon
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
  const [topbarStrip, setTopbarStrip] = useState([])
  const [topbarHidden, setTopbarHidden] = useState([]) // icons hidden on their own, by key
  const topbarBusyRef = useRef(false)
  const [topbarBusy, setTopbarBusy] = useState(false)
  const toast = useToast()

  useEffect(() => {
    Promise.all([
      startupApi.getStartup().then((r) => setStartup(r.enabled)).catch(() => {}),
      smokeApi.getTopbarNotify().then((r) => { setTopbarMuted(r.muted); setTopbarStrip(r.strip ?? []); setTopbarHidden(r.hidden ?? []) }).catch(() => {}),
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

  // Shows or hides one item in the top bar ('strip') or the dock.
  async function toggleBarItem(place, owner, enabled) {
    if (topbarBusyRef.current) return
    topbarBusyRef.current = true
    setTopbarBusy(true)
    // The dock stores what is off, the top bar what is on.
    const inStrip = place === 'strip'
    const [before, setList] = inStrip ? [topbarStrip, setTopbarStrip] : [topbarMuted, setTopbarMuted]
    setList(enabled === inStrip ? [...before, owner] : before.filter((o) => o !== owner))
    try {
      if (inStrip) setList((await smokeApi.setTopbarStrip(owner, enabled)).strip)
      else setList((await smokeApi.setTopbarNotify(owner, enabled)).muted)
      notifyTopbarChanged()
    } catch (e) {
      setList(before)
      toast(e.message, 'error')
    } finally {
      topbarBusyRef.current = false
      setTopbarBusy(false)
    }
  }

  // Shows or hides one dock icon by key. Hiding happens by right-clicking the icon; Settings gives it back.
  async function toggleTopbarIcon(key, enabled) {
    if (topbarBusyRef.current) return
    topbarBusyRef.current = true
    setTopbarBusy(true)
    try {
      const r = await smokeApi.setTopbarIcon(key, enabled)
      setTopbarHidden(r.hidden)
      toast(enabled ? 'The icon is back in the dock.' : 'The icon is hidden from the dock.')
    } catch (e) {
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
            </div>
          </section>

          <BarsSection
            strip={topbarStrip}
            muted={topbarMuted}
            toggle={toggleBarItem}
            hidden={topbarHidden}
            toggleIcon={toggleTopbarIcon}
            busy={topbarBusy || loading}
          />

          <SectionsSection hiddenNav={hiddenNav} toggleNavShown={toggleNavShown} />

        </>
      )}

      {tab === 'general' && <UpdatesSection />}

      {tab === 'workspaces' && <WorkspacesSection />}

      {tab === 'integrations' && <ClaudeCodeSetup />}
    </div>
    </PageShell>
  )
}
