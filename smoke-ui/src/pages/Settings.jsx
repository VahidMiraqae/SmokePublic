import { useEffect, useRef, useState } from 'react'
import { NavLink, useOutletContext } from 'react-router-dom'
import { homeLink, navGroups, settingsLinks, topbarSections } from '../sections.js'
import { startupApi, smokeApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useLanNav, isShown, sectionKey } from '../lib/lanNav.js'
import PageHeader from '../components/PageHeader.jsx'
import Loading from '../components/Loading.jsx'

const TABS = [
  { key: 'general', label: 'General' },
  { key: 'left', label: 'Left panel' },
  { key: 'topbar', label: 'Top bar' },
  { key: 'admin', label: 'Admin pages' },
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
  const allowed = useLanNav()
  const visibleSettings = settingsLinks.filter((l) => isShown(l, allowed))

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
    <div className="settings-page">
      <PageHeader title="Settings" subtitle="How Smoke starts, what it shows, and where its admin pages are." />
      <div className="tabs" role="tablist">
        {TABS.map((t) => (
          <button
            key={t.key}
            role="tab"
            aria-selected={tab === t.key}
            className={`tab${tab === t.key ? ' active' : ''}`}
            onClick={() => setTab(t.key)}
          >
            {t.label}
          </button>
        ))}
      </div>

      {loading && <Loading label="settings" />}

      {tab === 'general' && (
        <>
          <section className="settings-section">
            <h2>Startup</h2>
            <label className="flex gap-8 items-center">
              <input
                type="checkbox"
                checked={startup}
                disabled={startupBusy || loading}
                onChange={(e) => toggleStartup(e.target.checked)}
              />
              Run at Startup
            </label>
            <div className="hint">Start Smoke automatically when you sign in to Windows.</div>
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

          <section className="settings-section">
            <h2>About</h2>
            <div className="flex gap-12 items-center">
              <a href="https://github.com/VahidMiraqae/SmokePublic" target="_blank" rel="noreferrer">GitHub repository</a>
              <a href="https://github.com/VahidMiraqae/SmokePublic/issues/new" target="_blank" rel="noreferrer">Report an issue</a>
            </div>
          </section>
        </>
      )}

      {tab === 'left' && (
        <section className="settings-section">
          <h2>Left panel</h2>
          <div className="hint">Choose which sections appear in the left panel.</div>
          {[homeLink, ...navGroups.flatMap((g) => g.links)].map((link) => (
            <label key={link.to} className="flex gap-8 items-center">
              <input
                type="checkbox"
                checked={!hiddenNav.includes(sectionKey(link.to))}
                onChange={(e) => toggleNavShown(sectionKey(link.to), e.target.checked)}
              />
              {link.label}
            </label>
          ))}
        </section>
      )}

      {tab === 'topbar' && (
        <section className="settings-section">
          <h2>Top bar notifications</h2>
          <div className="hint">Choose which sections show notifications in the top bar.</div>
          {topbarSections.map((s) => (
            <label key={s.owner} className="flex gap-8 items-center">
              <input
                type="checkbox"
                checked={!topbarMuted.includes(s.owner)}
                disabled={loading || topbarBusy}
                onChange={(e) => toggleTopbarNotify(s.owner, e.target.checked)}
              />
              {s.label}
            </label>
          ))}
        </section>
      )}

      {tab === 'integrations' && <ClaudeCodeSetup />}

      {tab === 'admin' && (
        <section className="settings-section">
          <h2>Admin pages</h2>
          <div className="settings-links">
            {visibleSettings.map((link) => {
              const Icon = link.icon
              return (
                <NavLink key={link.to} to={link.to}>
                  {Icon && <Icon />}
                  {link.label}
                </NavLink>
              )
            })}
          </div>
        </section>
      )}
    </div>
  )
}
