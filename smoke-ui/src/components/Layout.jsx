import { Suspense, useEffect, useState } from 'react'
import { NavLink, Outlet, useLocation } from 'react-router-dom'
import { Sun, Moon, Settings, Star, MoreVertical, EyeOff, Palette, Pin, ExternalLink, Copy, Cog } from 'lucide-react'
import { homeLink, navGroups, navLinks } from '../sections.js'
import { useUpdate } from '../updates/useUpdate.js'
import { getTheme, applyTheme } from '../theme.js'
import { smokeApi, workspacesApi } from '../api.js'
import { useLanNav, isShown, sectionKey } from '../lib/lanNav.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import { splitSections } from '../lib/splitSections.js'
import TopBar from './TopBar.jsx'
import Dialog from './Dialog.jsx'
import '../lib/timerWatcher.js'
import CommandPalette from './CommandPalette.jsx'
import ErrorBoundary from './ErrorBoundary.jsx'
import Loading from './Loading.jsx'

const NAV_HIDDEN_KEY = 'smoke.nav.hidden'
const NAV_FAVORITES_KEY = 'smoke.nav.favorites'
const NAV_DEFAULTS_KEY = 'smoke.nav.defaults'
const NAV_COLORS_KEY = 'smoke.nav.colors'
const NAV_PINNED_KEY = 'smoke.nav.pinned'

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
  const [colors, setColors] = useState(() => kvGet(NAV_COLORS_KEY, {}))
  const [pinned, setPinned] = useState(() => kvGet(NAV_PINNED_KEY, []))
  // Per-item kebab menu: { key, x, y } for the item being configured.
  const [itemMenu, setItemMenu] = useState(null)
  // Color picker dialog state: { key, label } when open.
  const [colorPicker, setColorPicker] = useState(null)
  // Group settings dialog state: { groupLabel } when open.
  const [groupSettings, setGroupSettings] = useState(null)
  const { update } = useUpdate()
  const { pathname } = useLocation()
  const [workspaceName, setWorkspaceName] = useState('')
  const allowed = useLanNav()
  const isVisible = (l) => isShown(l, allowed) && !hiddenNav.includes(sectionKey(l.to))
  const favoriteLinks = [homeLink, ...navGroups.flatMap((g) => g.links)].filter((l) => favorites.includes(sectionKey(l.to)) && isVisible(l))
  // Favorites leave their own group and go to the Favorites group at the top.
  const visibleGroups = navGroups
    .map((g) => ({ ...g, links: g.links.filter((l) => isVisible(l) && !favorites.includes(sectionKey(l.to))) }))
    .filter((g) => g.links.length > 0)
    .map((g) => ({
      ...g,
      // Pinned items move to the front of their group, keeping their relative order.
      links: [...g.links].sort((a, b) => {
        const pa = pinned.includes(sectionKey(a.to)) ? 0 : 1
        const pb = pinned.includes(sectionKey(b.to)) ? 0 : 1
        return pa - pb
      }),
    }))

  // The current data workspace, shown under the brand so the user knows which data is open.
  useEffect(() => {
    workspacesApi.list().then((r) => setWorkspaceName(r.activeName ?? '')).catch(() => {})
    const onChanged = (e) => setWorkspaceName(e.detail ?? '')
    window.addEventListener('workspaces-changed', onChanged)
    return () => window.removeEventListener('workspaces-changed', onChanged)
  }, [])

  useEffect(() => {
    if (!itemMenu) return
    const close = () => setItemMenu(null)
    window.addEventListener('click', close)
    return () => window.removeEventListener('click', close)
  }, [itemMenu])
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

  function setColor(key, color) {
    const next = { ...colors }
    if (color) {
      next[key] = color
    } else {
      delete next[key]
    }
    setColors(next)
    kvSet(NAV_COLORS_KEY, next)
  }

  function togglePin(key) {
    const next = pinned.includes(key) ? pinned.filter((k) => k !== key) : [...pinned, key]
    setPinned(next)
    kvSet(NAV_PINNED_KEY, next)
  }

  function copyLink(key) {
    const link = navLinks.find((l) => sectionKey(l.to) === key)
    if (link) navigator.clipboard?.writeText(link.to).catch(() => {})
  }

  function hideItem(key) {
    toggleNavShown(key, false)
    setItemMenu(null)
  }

  // Get all links that belong to a specific group (for group settings dialog)
  function getGroupLinks(groupLabel) {
    if (groupLabel === 'Favorites') {
      return [homeLink, ...navGroups.flatMap((g) => g.links)].filter((l) => favorites.includes(sectionKey(l.to)))
    }
    const group = navGroups.find((g) => g.label === groupLabel)
    if (!group) return []
    // Include the home link if it's in this group (it won't be, but for completeness)
    return group.links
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
      <aside className="sidebar">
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
        <nav>
          {isVisible(homeLink) && !favorites.includes(sectionKey(homeLink.to)) && (
            <div className="nav-item-wrapper">
              <NavLink to={homeLink.to} end={homeLink.end} style={colors[sectionKey(homeLink.to)] ? { color: colors[sectionKey(homeLink.to)] } : undefined}>
                <homeLink.icon />
                {homeLink.label}
              </NavLink>
              <button
                className="btn btn-ghost btn-icon btn-sm nav-item-kebab"
                title="Menu"
                onClick={(e) => { e.stopPropagation(); setItemMenu({ key: sectionKey(homeLink.to), label: homeLink.label, x: e.clientX, y: e.clientY }) }}
              >
                <MoreVertical size={14} />
              </button>
            </div>
          )}
          {favoriteLinks.length > 0 && (
            <div className="nav-group">
              <div className="nav-group-title-row">
                <span className="nav-group-title">Favorites</span>
                <button
                  className="btn btn-ghost btn-icon btn-sm nav-group-gear"
                  title="Group settings"
                  onClick={() => setGroupSettings({ groupLabel: 'Favorites' })}
                >
                  <Cog size={14} />
                </button>
              </div>
              {favoriteLinks.map((link) => {
                const Icon = link.icon
                const key = sectionKey(link.to)
                return (
                  <div key={link.to} className="nav-item-wrapper">
                    <NavLink to={link.to} end={link.end} style={colors[key] ? { color: colors[key] } : undefined}>
                      {Icon && <Icon />}
                      {link.label}
                    </NavLink>
                    <button
                      className="btn btn-ghost btn-icon btn-sm nav-item-kebab"
                      title="Menu"
                      onClick={(e) => { e.stopPropagation(); setItemMenu({ key, label: link.label, x: e.clientX, y: e.clientY }) }}
                    >
                      <MoreVertical size={14} />
                    </button>
                  </div>
                )
              })}
            </div>
          )}
          {visibleGroups.map((group) => (
            <div key={group.label} className="nav-group">
              <div className="nav-group-title-row">
                <span className="nav-group-title">{group.label}</span>
                <button
                  className="btn btn-ghost btn-icon btn-sm nav-group-gear"
                  title="Group settings"
                  onClick={() => setGroupSettings({ groupLabel: group.label })}
                >
                  <Cog size={14} />
                </button>
              </div>
              {group.links.map((link) => {
                const Icon = link.icon
                const key = sectionKey(link.to)
                return (
                  <div key={link.to} className="nav-item-wrapper">
                    <NavLink to={link.to} end={link.end} style={colors[key] ? { color: colors[key] } : undefined}>
                      {Icon && <Icon />}
                      {link.label}
                    </NavLink>
                    <button
                      className="btn btn-ghost btn-icon btn-sm nav-item-kebab"
                      title="Menu"
                      onClick={(e) => { e.stopPropagation(); setItemMenu({ key, label: link.label, x: e.clientX, y: e.clientY }) }}
                    >
                      <MoreVertical size={14} />
                    </button>
                  </div>
                )
              })}
            </div>
          ))}
        </nav>
        {itemMenu && (
          <>
            <div className="menu-backdrop" onClick={() => setItemMenu(null)} onContextMenu={(e) => { e.preventDefault(); setItemMenu(null) }} />
            <div className="menu nav-item-menu" style={{ position: 'fixed', left: itemMenu.x, top: itemMenu.y }}>
              <button className="menu-item" onClick={() => { toggleFavorite(itemMenu.key); setItemMenu(null) }}>
                <Star size={14} style={{ marginRight: 8, verticalAlign: -2 }} />
                {favorites.includes(itemMenu.key) ? 'Remove from favorites' : 'Add to favorites'}
              </button>
              <button className="menu-item" onClick={() => { togglePin(itemMenu.key); setItemMenu(null) }}>
                <Pin size={14} style={{ marginRight: 8, verticalAlign: -2 }} />
                {pinned.includes(itemMenu.key) ? 'Unpin' : 'Pin to top'}
              </button>
              <button className="menu-item" onClick={() => hideItem(itemMenu.key)}>
                <EyeOff size={14} style={{ marginRight: 8, verticalAlign: -2 }} />
                Hide
              </button>
              <button className="menu-item" onClick={() => { setColorPicker({ key: itemMenu.key, label: itemMenu.label }); setItemMenu(null) }}>
                <Palette size={14} style={{ marginRight: 8, verticalAlign: -2 }} />
                Set color
              </button>
              <button className="menu-item" onClick={() => { copyLink(itemMenu.key); setItemMenu(null) }}>
                <Copy size={14} style={{ marginRight: 8, verticalAlign: -2 }} />
                Copy link
              </button>
              <a
                className="menu-item"
                href={[homeLink, ...navGroups.flatMap((g) => g.links)].find((l) => sectionKey(l.to) === itemMenu.key)?.to ?? '#'}
                target="_blank"
                rel="noreferrer"
                onClick={() => setItemMenu(null)}
              >
                <ExternalLink size={14} style={{ marginRight: 8, verticalAlign: -2 }} />
                Open in new tab
              </a>
            </div>
          </>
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
      {colorPicker && (
        <Dialog
          title={`Set color for "${colorPicker.label}"`}
          onClose={() => setColorPicker(null)}
          footer={
            <button className="btn btn-secondary" onClick={() => setColorPicker(null)}>Close</button>
          }
        >
          <div className="field">
            <label>Color</label>
            <div className="flex gap-8 items-center">
              <input
                type="color"
                value={colors[colorPicker.key] || '#6b7280'}
                onChange={(e) => setColor(colorPicker.key, e.target.value)}
                style={{ width: 48, height: 32, padding: 0, border: '1px solid var(--border)', borderRadius: 4 }}
              />
              {colors[colorPicker.key] && (
                <button className="btn btn-ghost btn-sm" onClick={() => setColor(colorPicker.key, '')}>
                  Clear
                </button>
              )}
            </div>
          </div>
        </Dialog>
      )}
      {groupSettings && (
        <Dialog
          title={`Manage "${groupSettings.groupLabel}" items`}
          onClose={() => setGroupSettings(null)}
          footer={
            <button className="btn btn-secondary" onClick={() => setGroupSettings(null)}>Done</button>
          }
        >
          <div className="field">
            <label>Show/hide menu items:</label>
            <div style={{ maxHeight: 300, overflowY: 'auto', marginTop: 8 }}>
              {getGroupLinks(groupSettings.groupLabel).map((link) => {
                const key = sectionKey(link.to)
                const isHidden = hiddenNav.includes(key)
                return (
                  <div key={key} className="flex gap-8 items-center" style={{ padding: '6px 0' }}>
                    <input
                      type="checkbox"
                      checked={!isHidden}
                      onChange={(e) => toggleNavShown(key, e.target.checked)}
                      title="Visible"
                    />
                    <span style={{ flex: 1 }}>{link.label}</span>
                  </div>
                )
              })}
            </div>
          </div>
        </Dialog>
      )}
      </div>
    </div>
  )
}
