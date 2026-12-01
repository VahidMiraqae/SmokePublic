import { Suspense, useEffect, useState } from 'react'
import { NavLink, Outlet } from 'react-router-dom'
import { Sun, Moon, Settings } from 'lucide-react'
import { homeLink, navGroups } from '../sections.js'
import { getTheme, applyTheme } from '../theme.js'
import { smokeApi } from '../api.js'
import { useLanNav, isShown, sectionKey } from '../lib/lanNav.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import TopBar from './TopBar.jsx'
import '../lib/timerWatcher.js'
import CommandPalette from './CommandPalette.jsx'

const NAV_HIDDEN_KEY = 'ashort.nav.hidden'

export default function Layout() {
  const [theme, setTheme] = useState(getTheme)
  const [update, setUpdate] = useState(null)
  const [hiddenNav, setHiddenNav] = useState(() => kvGet(NAV_HIDDEN_KEY, []))
  const allowed = useLanNav()
  const visibleGroups = navGroups
    .map((g) => ({ ...g, links: g.links.filter((l) => isShown(l, allowed) && !hiddenNav.includes(sectionKey(l.to))) }))
    .filter((g) => g.links.length > 0)
  // A page shown inside a Workspace pane (an iframe) renders without the shell.
  const embedded = window.self !== window.top
  // Settings reads and changes the same state as the left panel.
  const outletContext = { update, setUpdate, hiddenNav, toggleNavShown }

  function toggleTheme() {
    const next = theme === 'dark' ? 'light' : 'dark'
    setTheme(next)
    applyTheme(next)
  }

  useEffect(() => {
    smokeApi.getUpdate().then(setUpdate).catch(() => setUpdate({ failed: true }))
  }, [])

  function toggleNavShown(key, shown) {
    const next = shown ? hiddenNav.filter((k) => k !== key) : [...hiddenNav, key]
    setHiddenNav(next)
    kvSet(NAV_HIDDEN_KEY, next)
  }

  if (embedded) {
    return (
      <div className="app-root">
        <div className="app">
          <main className="content embedded">
            <Suspense fallback={<p className="text-secondary">Loading…</p>}>
              <Outlet context={outletContext} />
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
            <NavLink
              to="/settings"
              className="btn btn-ghost btn-icon btn-sm"
              title={update?.available ? `Settings (Smoke ${update.latest} is available)` : 'Settings'}
            >
              <Settings />
              {update?.available && <span className="update-dot" />}
            </NavLink>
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
          <Outlet context={outletContext} />
        </Suspense>
      </main>
      </div>
    </div>
  )
}
