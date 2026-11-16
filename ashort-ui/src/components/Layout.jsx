import { Suspense, useEffect, useState } from 'react'
import { NavLink, Outlet } from 'react-router-dom'
import { Sun, Moon, Settings } from 'lucide-react'
import { navLinks } from '../sections.js'
import { getTheme, applyTheme } from '../theme.js'
import { serviceApi } from '../api.js'
import { useToast } from './Toast.jsx'
import TopBar from './TopBar.jsx'
import '../lib/timerWatcher.js'
import '../lib/todoWatcher.js'
import CommandPalette from './CommandPalette.jsx'
import Dialog from './Dialog.jsx'

export default function Layout() {
  const [theme, setTheme] = useState(getTheme)
  const [settingsOpen, setSettingsOpen] = useState(false)
  const [startup, setStartup] = useState(false)
  const [busy, setBusy] = useState(false)
  const toast = useToast()

  function toggleTheme() {
    const next = theme === 'dark' ? 'light' : 'dark'
    setTheme(next)
    applyTheme(next)
  }

  function openSettings() {
    setSettingsOpen(true)
    serviceApi.getStartup().then((r) => setStartup(r.enabled)).catch(() => {})
  }

  async function toggleStartup(enabled) {
    if (busy) return
    setBusy(true)
    setStartup(enabled)
    try {
      const r = await serviceApi.setStartup(enabled)
      setStartup(r.enabled)
      toast(enabled ? 'AShort will run at startup.' : 'AShort will not run at startup.')
    } catch (e) {
      setStartup(!enabled)
      toast(e.message, 'error')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="app-root">
      <TopBar />
      <CommandPalette />
      <div className="app">
      <aside className="sidebar">
        <div className="brand-row">
          <span className="brand">AShort</span>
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
          {navLinks.map((link) => {
            const Icon = link.icon
            return (
              <NavLink key={link.to} to={link.to} end={link.end}>
                {Icon && <Icon />}
                {link.label}
              </NavLink>
            )
          })}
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
          <div className="hint">Start AShort automatically when you sign in to Windows.</div>
        </Dialog>
      )}
    </div>
  )
}
