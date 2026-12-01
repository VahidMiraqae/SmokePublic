import { Suspense, useEffect, useState } from 'react'
import { NavLink, Outlet } from 'react-router-dom'
import { Sun, Moon, Settings } from 'lucide-react'
import { homeLink, navGroups, settingsLinks, topbarSections } from '../sections.js'
import { getTheme, applyTheme } from '../theme.js'
import { startupApi, smokeApi } from '../api.js'
import { useToast } from './Toast.jsx'
import { useLanNav, isShown, sectionKey } from '../lib/lanNav.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import TopBar from './TopBar.jsx'
import '../lib/timerWatcher.js'
import CommandPalette from './CommandPalette.jsx'
import Dialog from './Dialog.jsx'

const NAV_HIDDEN_KEY = 'ashort.nav.hidden'

export default function Layout() {
  const [theme, setTheme] = useState(getTheme)
  const [settingsOpen, setSettingsOpen] = useState(false)
  const [startup, setStartup] = useState(false)
  const [busy, setBusy] = useState(false)
  const [topbarMuted, setTopbarMuted] = useState([])
  const [hiddenNav, setHiddenNav] = useState(() => kvGet(NAV_HIDDEN_KEY, []))
  const toast = useToast()
  const allowed = useLanNav()
  const visibleGroups = navGroups
    .map((g) => ({ ...g, links: g.links.filter((l) => isShown(l, allowed) && !hiddenNav.includes(sectionKey(l.to))) }))
    .filter((g) => g.links.length > 0)
  const visibleSettings = settingsLinks.filter((l) => isShown(l, allowed))
  // A page shown inside a Workspace pane (an iframe) renders without the shell.
  const embedded = window.self !== window.top

  function toggleTheme() {
    const next = theme === 'dark' ? 'light' : 'dark'
    setTheme(next)
    applyTheme(next)
  }

  function openSettings() {
    setSettingsOpen(true)
    startupApi.getStartup().then((r) => setStartup(r.enabled)).catch(() => {})
    smokeApi.getTopbarNotify().then((r) => setTopbarMuted(r.muted)).catch(() => {})
  }

  function toggleNavShown(key, shown) {
    const next = shown ? hiddenNav.filter((k) => k !== key) : [...hiddenNav, key]
    setHiddenNav(next)
    kvSet(NAV_HIDDEN_KEY, next)
  }

  async function toggleTopbarNotify(owner, enabled) {
    const before = topbarMuted
    setTopbarMuted(enabled ? before.filter((o) => o !== owner) : [...before, owner])
    try {
      const r = await smokeApi.setTopbarNotify(owner, enabled)
      setTopbarMuted(r.muted)
    } catch (e) {
      setTopbarMuted(before)
      toast(e.message, 'error')
    }
  }

  async function toggleStartup(enabled) {
    if (busy) return
    setBusy(true)
    setStartup(enabled)
    try {
      const r = await startupApi.setStartup(enabled)
      setStartup(r.enabled)
      toast(enabled ? 'Smoke will run at startup.' : 'Smoke will not run at startup.')
    } catch (e) {
      setStartup(!enabled)
      toast(e.message, 'error')
    } finally {
      setBusy(false)
    }
  }

  if (embedded) {
    return (
      <div className="app-root">
        <div className="app">
          <main className="content embedded">
            <Suspense fallback={<p className="text-secondary">Loading…</p>}>
              <Outlet />
            </Suspense>
          </main>
        </div>
      </div>
    )
  }

  return (
    <div className="app-root">
      <TopBar />
      <CommandPalette />
      <div className="app">
      <aside className="sidebar">
        <div className="brand-row">
          <span className="brand"><img src="/favicon.svg" alt="" className="brand-mark" /></span>
          <div className="flex gap-6">
            <button
              className="btn btn-ghost btn-icon btn-sm"
              onClick={openSettings}
              title="Settings"
            >
              <Settings />
            </button>
            <button
              className="btn btn-ghost btn-icon btn-sm"
              onClick={toggleTheme}
              title={theme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
            >
              {theme === 'dark' ? <Sun /> : <Moon />}
            </button>
          </div>
        </div>
        <nav>
          {isShown(homeLink, allowed) && !hiddenNav.includes('home') && (
            <NavLink to={homeLink.to} end={homeLink.end}>
              <homeLink.icon />
              {homeLink.label}
            </NavLink>
          )}
          {visibleGroups.map((group) => (
            <div key={group.label}>
              <div className="nav-group-title">{group.label}</div>
              {group.links.map((link) => {
                const Icon = link.icon
                return (
                  <NavLink key={link.to} to={link.to} end={link.end}>
                    {Icon && <Icon />}
                    {link.label}
                  </NavLink>
                )
              })}
            </div>
          ))}
        </nav>
      </aside>
      <main className="content">
        {/* Boundary sits inside the shell so the sidebar survives a page
            chunk loading in. */}
        <Suspense fallback={<p className="text-secondary">Loading…</p>}>
          <Outlet />
        </Suspense>
      </main>
      </div>

      {settingsOpen && (
        <Dialog title="Settings" onClose={() => setSettingsOpen(false)}>
          <label className="flex gap-8 items-center">
            <input
              type="checkbox"
              checked={startup}
              disabled={busy}
              onChange={(e) => toggleStartup(e.target.checked)}
            />
            Run at Startup
          </label>
          <div className="hint">Start Smoke automatically when you sign in to Windows.</div>
          <div className="nav-group-title">Left panel</div>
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
          <div className="nav-group-title">Top bar notifications</div>
          {topbarSections.map((s) => (
            <label key={s.owner} className="flex gap-8 items-center">
              <input
                type="checkbox"
                checked={!topbarMuted.includes(s.owner)}
                onChange={(e) => toggleTopbarNotify(s.owner, e.target.checked)}
              />
              {s.label}
            </label>
          ))}
          <div className="nav-group-title">Admin pages</div>
          <div className="settings-links">
            {visibleSettings.map((link) => {
              const Icon = link.icon
              return (
                <NavLink key={link.to} to={link.to} onClick={() => setSettingsOpen(false)}>
                  {Icon && <Icon />}
                  {link.label}
                </NavLink>
              )
            })}
          </div>
        </Dialog>
      )}
    </div>
  )
}
