import { Suspense, useEffect, useState } from 'react'
import { NavLink, Outlet } from 'react-router-dom'
import { Sun, Moon, Settings } from 'lucide-react'
import { homeLink, navGroups, settingsLinks } from '../sections.js'
import { getTheme, applyTheme } from '../theme.js'
import { useLanNav, isShown } from '../lib/lanNav.js'
import TopBar from './TopBar.jsx'
import '../lib/timerWatcher.js'
import CommandPalette from './CommandPalette.jsx'
import Dialog from './Dialog.jsx'

export default function Layout() {
  const [theme, setTheme] = useState(getTheme)
  const [settingsOpen, setSettingsOpen] = useState(false)
  const allowed = useLanNav()
  const visibleGroups = navGroups
    .map((g) => ({ ...g, links: g.links.filter((l) => isShown(l, allowed)) }))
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
          <span className="brand"><img src="/favicon.svg" alt="" className="brand-mark" />AShort</span>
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
          {isShown(homeLink, allowed) && (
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
