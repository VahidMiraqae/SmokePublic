import { Suspense, useEffect, useState } from 'react'
import { NavLink, Outlet, useLocation } from 'react-router-dom'
import { Sun, Moon, Settings, Star } from 'lucide-react'
import { homeLink, navGroups } from '../sections.js'
import { useUpdate } from '../updates/useUpdate.js'
import { getTheme, applyTheme } from '../theme.js'
import { smokeApi, workspacesApi } from '../api.js'
import { useLanNav, isShown, sectionKey } from '../lib/lanNav.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import { splitSections } from '../lib/splitSections.js'
import TopBar from './TopBar.jsx'
import '../lib/timerWatcher.js'
import CommandPalette from './CommandPalette.jsx'
import ErrorBoundary from './ErrorBoundary.jsx'
import Loading from './Loading.jsx'

const NAV_HIDDEN_KEY = 'smoke.nav.hidden'
const NAV_FAVORITES_KEY = 'smoke.nav.favorites'
const NAV_DEFAULTS_KEY = 'smoke.nav.defaults'

const DEFAULT_HIDDEN = navGroups.filter((g) => g.hiddenByDefault).flatMap((g) => g.links.map((l) => sectionKey(l.to)))

// Sections of a hiddenByDefault group start hidden. This runs once: it adds them to the saved hidden list, so an
// existing user does not see them appear. After that the saved list is the only source.
function initialHiddenNav() {
  const saved = splitSections(kvGet(NAV_HIDDEN_KEY, []))
  if (kvGet(NAV_DEFAULTS_KEY, false)) return saved
  const next = [...new Set([...saved, ...DEFAULT_HIDDEN])]
  kvSet(NAV_HIDDEN_KEY, next)
  kvSet(NAV_DEFAULTS_KEY, true)
  return next
}

export default function Layout() {
  const [theme, setTheme] = useState(getTheme)
  const [hiddenNav, setHiddenNav] = useState(initialHiddenNav)
  const [favorites, setFavorites] = useState(() => splitSections(kvGet(NAV_FAVORITES_KEY, [])))
  // The left panel's edit mode, and the right-click menu that opens it.
  const [editing, setEditing] = useState(false)
  const [menu, setMenu] = useState(null)
  const { update } = useUpdate()
  const { pathname } = useLocation()
  const [workspaceName, setWorkspaceName] = useState('')
  const allowed = useLanNav()
  const isVisible = (l) => isShown(l, allowed) && !hiddenNav.includes(sectionKey(l.to))
  const favoriteLinks = navGroups.flatMap((g) => g.links).filter((l) => favorites.includes(sectionKey(l.to)) && isVisible(l))
  // Favorites leave their own group and go to the Favorites group at the top.
  const visibleGroups = navGroups
    .map((g) => ({ ...g, links: g.links.filter((l) => isVisible(l) && !favorites.includes(sectionKey(l.to))) }))
    .filter((g) => g.links.length > 0)

  // The current data workspace, shown under the brand so the user knows which data is open.
  useEffect(() => {
    workspacesApi.list().then((r) => setWorkspaceName(r.activeName ?? '')).catch(() => {})
    const onChanged = (e) => setWorkspaceName(e.detail ?? '')
    window.addEventListener('workspaces-changed', onChanged)
    return () => window.removeEventListener('workspaces-changed', onChanged)
  }, [])

  useEffect(() => {
    if (!menu) return
    const close = () => setMenu(null)
    window.addEventListener('click', close)
    return () => window.removeEventListener('click', close)
  }, [menu])
  // A page shown inside a Multitask pane (an iframe) renders without the shell.
  const embedded = window.self !== window.top
  // Settings reads and changes the same state as the left panel.
  const outletContext = { hiddenNav, toggleNavShown }

  function toggleTheme() {
    const next = theme === 'dark' ? 'light' : 'dark'
    setTheme(next)
    applyTheme(next)
  }

  function toggleNavShown(key, shown) {
    const next = shown ? hiddenNav.filter((k) => k !== key) : [...hiddenNav, key]
    setHiddenNav(next)
    kvSet(NAV_HIDDEN_KEY, next)
  }

  function toggleFavorite(key) {
    const next = favorites.includes(key) ? favorites.filter((k) => k !== key) : [...favorites, key]
    setFavorites(next)
    kvSet(NAV_FAVORITES_KEY, next)
  }

  if (embedded) {
    return (
      <div className="app-root">
        <div className="app">
          <main className="content embedded">
            <ErrorBoundary resetKey={pathname}>
              <Suspense fallback={<Loading />}>
                <Outlet context={outletContext} />
              </Suspense>
            </ErrorBoundary>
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
      <aside className="sidebar" onContextMenu={(e) => { e.preventDefault(); setMenu({ x: e.clientX, y: e.clientY }) }}>
        <div className="brand-row">
          <span className="brand">
            <img src="/favicon.svg" alt="" className="brand-mark" />
          </span>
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
        {workspaceName && <div className="brand-workspace" title="Current data workspace">{workspaceName}</div>}
        {menu && (
          <div className="menu menu-anchored" role="menu" style={{ left: menu.x, top: menu.y }}>
            <button className="menu-item" role="menuitem" onClick={() => { setEditing(true); setMenu(null) }}>Edit menu</button>
          </div>
        )}
        {editing ? (
          <nav>
            <div className="flex gap-8 items-center" style={{ justifyContent: 'space-between', padding: '4px 8px' }}>
              <span className="nav-group-title">Edit menu</span>
              <button className="btn btn-sm" onClick={() => setEditing(false)}>Done</button>
            </div>
            {[homeLink, ...navGroups.flatMap((g) => g.links)].map((link) => {
              const key = sectionKey(link.to)
              const fav = favorites.includes(key)
              return (
                <div key={key} className="flex gap-8 items-center" style={{ padding: '4px 8px' }}>
                  <input type="checkbox" checked={!hiddenNav.includes(key)} onChange={(e) => toggleNavShown(key, e.target.checked)} title="Visible" />
                  <span style={{ flex: 1 }}>{link.label}</span>
                  <button className="btn btn-ghost btn-icon btn-sm" title={fav ? 'Remove from favorites' : 'Add to favorites'} onClick={() => toggleFavorite(key)}>
                    <Star fill={fav ? 'currentColor' : 'none'} />
                  </button>
                </div>
              )
            })}
          </nav>
        ) : (
          <nav>
            {isVisible(homeLink) && (
              <NavLink to={homeLink.to} end={homeLink.end}>
                <homeLink.icon />
                {homeLink.label}
              </NavLink>
            )}
            {favoriteLinks.length > 0 && (
              <div className="nav-group">
                <div className="nav-group-title">Favorites</div>
                {favoriteLinks.map((link) => {
                  const Icon = link.icon
                  return (
                    <NavLink key={link.to} to={link.to} end={link.end}>
                      {Icon && <Icon />}
                      {link.label}
                    </NavLink>
                  )
                })}
              </div>
            )}
            {visibleGroups.map((group) => (
              <div key={group.label} className="nav-group">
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
        )}
      </aside>
      <main className="content">
        {/* Boundary sits inside the shell so the sidebar survives a page
            chunk loading in. */}
        <ErrorBoundary resetKey={pathname}>
          <Suspense fallback={<Loading />}>
            <Outlet context={outletContext} />
          </Suspense>
        </ErrorBoundary>
      </main>
      </div>
    </div>
  )
}
