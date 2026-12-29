import { Suspense, useCallback, useEffect, useRef, useState } from 'react'
import { NavLink, Outlet, useLocation } from 'react-router-dom'
import { Sun, Moon, Settings, Star, EyeOff, Palette, Pin, ExternalLink, Copy, Columns2, Pencil, Eye, ChevronLeft, ChevronRight, ChevronUp, ChevronDown } from 'lucide-react'
import { homeLink, navGroups, navLinks } from '../sections.js'
import { useUpdate } from '../updates/useUpdate.js'
import { getTheme, applyTheme } from '../theme.js'
import { workspacesApi } from '../api.js'
import { useLanNav, isShown, sectionKey } from '../lib/lanNav.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import { splitSections } from '../lib/splitSections.js'
import TopBar from './TopBar.jsx'
import BesidePane from './BesidePane.jsx'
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
// How this window is arranged, so they stay in the browser: another PC has another screen.
const BESIDE_KEY = 'smoke.beside'
const NAV_COMPACT_KEY = 'smoke.nav.compact'
const NAV_ORDER_KEY = 'smoke.nav.order'

// The menu with names, as two columns of icons, or as one. The widths are in index.css.
const COMPACT_MODES = ['full', 'icons-2col', 'icons-1col']
const COMPACT_NAMES = { full: 'names', 'icons-2col': 'two columns of icons', 'icons-1col': 'one column of icons' }
// The mode whose width is nearest to where the edge of the menu is dragged.
const modeAt = (x) => (x > 140 ? 'full' : x > 65 ? 'icons-2col' : 'icons-1col')

// '1' is what the older menu, which had one icon mode, saved.
function initialCompactMode() {
  const saved = localStorage.getItem(NAV_COMPACT_KEY)
  return saved === '1' ? 'icons-1col' : COMPACT_MODES.includes(saved) ? saved : 'full'
}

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
  // The section shown next to this one, or null.
  const [beside, setBeside] = useState(() => localStorage.getItem(BESIDE_KEY))
  // Per-item menu: { to, key, label, x, y } for the item that was right-clicked.
  const [itemMenu, setItemMenu] = useState(null)
  // Color picker dialog state: { key, label } when open.
  const [colorPicker, setColorPicker] = useState(null)
  // While the menu is edited it shows every section, also the hidden ones, each with its own buttons.
  const [editMode, setEditMode] = useState(false)
  // Custom order of the sections: { groupLabel: [key1, key2, ...] }.
  const [navOrder, setNavOrder] = useState(() => kvGet(NAV_ORDER_KEY, {}))
  const [savedMode, setSavedMode] = useState(initialCompactMode)
  // Editing needs the names, so it shows the full menu without changing what is saved.
  const compactMode = editMode ? 'full' : savedMode
  const isFull = compactMode === 'full'
  // The section being dragged to another place, { group, key }, and the one it is over.
  const [dragged, setDragged] = useState(null)
  const [dropKey, setDropKey] = useState(null)
  // The grip on the menu's edge: { x, moved } while the pointer is down. The click that ends a drag does nothing.
  const grip = useRef(null)
  const navRef = useRef(null)
  const navItemsRef = useRef(null)
  // Whether there is more of the menu above and below what is on screen.
  const [more, setMore] = useState({ up: false, down: false })

  const { update } = useUpdate()
  const { pathname } = useLocation()
  const [workspaceName, setWorkspaceName] = useState('')
  const allowed = useLanNav()
  const isVisible = (l) => isShown(l, allowed) && (editMode || !hiddenNav.includes(sectionKey(l.to)))
  const favoriteLinks = [homeLink, ...navGroups.flatMap((g) => g.links)].filter((l) => favorites.includes(sectionKey(l.to)) && isVisible(l))
  // Favorites leave their own group and go to the Favorites group at the top.
  const visibleGroups = navGroups
    .map((g) => ({ ...g, links: g.links.filter((l) => isVisible(l) && !favorites.includes(sectionKey(l.to))) }))
    .filter((g) => g.links.length > 0)
    .map((g) => {
      // Apply custom order if saved.
      const savedOrder = navOrder[g.label] || []
      let links = [...g.links]
      if (savedOrder.length > 0) {
        links.sort((a, b) => {
          const ai = savedOrder.indexOf(sectionKey(a.to))
          const bi = savedOrder.indexOf(sectionKey(b.to))
          if (ai === -1 && bi === -1) return 0
          if (ai === -1) return 1
          if (bi === -1) return -1
          return ai - bi
        })
      }
      // Pinned items move to the front of their group, keeping their relative order.
      links.sort((a, b) => {
        const pa = pinned.includes(sectionKey(a.to)) ? 0 : 1
        const pb = pinned.includes(sectionKey(b.to)) ? 0 : 1
        return pa - pb
      })
      return { ...g, links }
    })

  // The current data workspace, shown in the status bar so the user knows which data is open.
  useEffect(() => {
    workspacesApi.list().then((r) => setWorkspaceName(r.activeName ?? '')).catch(() => {})
    const onChanged = (e) => setWorkspaceName(e.detail ?? '')
    window.addEventListener('workspaces-changed', onChanged)
    return () => window.removeEventListener('workspaces-changed', onChanged)
  }, [])

  const checkMore = useCallback(() => {
    const nav = navRef.current
    if (!nav) return
    const up = nav.scrollTop > 1
    const down = nav.scrollTop + nav.clientHeight < nav.scrollHeight - 1
    setMore((m) => (m.up === up && m.down === down ? m : { up, down }))
  }, [])
  // The window, the mode and the sections shown all change what fits.
  useEffect(() => {
    if (!navRef.current) return
    const observer = new ResizeObserver(checkMore)
    observer.observe(navRef.current)
    observer.observe(navItemsRef.current)
    return () => observer.disconnect()
  }, [checkMore])

  // A page shown inside a Multitask pane (an iframe) renders without the shell.
  const embedded = window.self !== window.top
  // Settings reads and changes the same state as the left panel.
  const outletContext = { hiddenNav, toggleNavShown, theme, toggleTheme }

  function toggleTheme() {
    const next = theme === 'dark' ? 'light' : 'dark'
    setTheme(next)
    applyTheme(next)
  }

  // Opens a section next to the current one; null closes it.
  function openBeside(to) {
    setBeside(to)
    if (to) localStorage.setItem(BESIDE_KEY, to)
    else localStorage.removeItem(BESIDE_KEY)
  }

  // The actions the sidebar controls do not carry: right-click a menu item for them.
  const openMenu = (e, link) => {
    e.preventDefault()
    e.stopPropagation()
    setItemMenu({ to: link.to, key: sectionKey(link.to), label: link.label, x: e.clientX, y: Math.min(e.clientY, window.innerHeight - 270) })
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

  // Puts a section in the place of another one of its group, as they are displayed.
  function reorderNavItems(groupLabel, fromKey, toKey) {
    const order = visibleGroups.find((g) => g.label === groupLabel)?.links.map((l) => sectionKey(l.to)) ?? []
    const from = order.indexOf(fromKey)
    const to = order.indexOf(toKey)
    if (from === -1 || to === -1 || from === to) return
    order.splice(to, 0, ...order.splice(from, 1))
    const next = { ...navOrder, [groupLabel]: order }
    setNavOrder(next)
    kvSet(NAV_ORDER_KEY, next)
  }

  function setCompactMode(mode) {
    setSavedMode(mode)
    localStorage.setItem(NAV_COMPACT_KEY, mode)
  }

  const gripProps = {
    onPointerDown: (e) => { e.currentTarget.setPointerCapture(e.pointerId); grip.current = { x: e.clientX, moved: false, down: true } },
    onPointerMove: (e) => {
      if (!grip.current?.down) return
      if (Math.abs(e.clientX - grip.current.x) > 4) grip.current.moved = true
      if (grip.current.moved && modeAt(e.clientX) !== savedMode) setCompactMode(modeAt(e.clientX))
    },
    onPointerUp: () => { if (grip.current) grip.current.down = false },
    onPointerCancel: () => { grip.current = null },
    onClick: () => {
      const wasDrag = grip.current?.moved
      grip.current = null
      if (!wasDrag) setCompactMode(COMPACT_MODES[(COMPACT_MODES.indexOf(savedMode) + 1) % COMPACT_MODES.length])
    },
    onKeyDown: (e) => {
      const step = { ArrowLeft: 1, ArrowRight: -1 }[e.key]
      const mode = step && COMPACT_MODES[COMPACT_MODES.indexOf(savedMode) + step]
      if (mode) { e.preventDefault(); setCompactMode(mode) }
    },
  }

  const scrollNav = (direction) => navRef.current?.scrollBy({ top: direction * navRef.current.clientHeight * 0.6, behavior: 'smooth' })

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

  // `group` is the group a section can be moved in; Home and the favorites have a fixed order.
  const navItem = (link, group) => {
    const Icon = link.icon
    const key = sectionKey(link.to)
    const isHidden = hiddenNav.includes(key)
    const isFavorite = favorites.includes(key)
    const canDrop = dragged && dragged.group === group && dragged.key !== key
    const dragProps = editMode && group ? {
      draggable: true,
      onDragStart: (e) => { setDragged({ group, key }); e.dataTransfer.effectAllowed = 'move' },
      onDragOver: (e) => { if (canDrop) { e.preventDefault(); if (dropKey !== key) setDropKey(key) } },
      onDrop: (e) => { if (canDrop) { e.preventDefault(); reorderNavItems(group, dragged.key, key) } },
      onDragEnd: () => { setDragged(null); setDropKey(null) },
    } : {}
    return (
      <div key={link.to} {...dragProps} onContextMenu={(e) => openMenu(e, link)}
        className={`nav-item-wrapper${isHidden ? ' edit-hidden' : ''}${canDrop && dropKey === key ? ' drag-over' : ''}`}>
        <NavLink to={link.to} end={link.end} draggable={editMode ? false : undefined} style={colors[key] ? { color: colors[key] } : undefined}
          title={!isFull ? link.label : editMode && group ? `${link.label} (drag to move)` : undefined}>
          {Icon && <Icon />}
          {isFull && <span className="nav-label">{link.label}</span>}
        </NavLink>
        {editMode && (
          <div className="nav-item-controls">
            <button className="btn btn-ghost btn-icon btn-sm" title="Set color" onClick={() => setColorPicker({ key, label: link.label })}><Palette /></button>
            <button className="btn btn-ghost btn-icon btn-sm" title={isFavorite ? 'Remove from favorites' : 'Add to favorites'} onClick={() => toggleFavorite(key)}>
              <Star fill={isFavorite ? 'currentColor' : 'none'} />
            </button>
            <button className="btn btn-ghost btn-icon btn-sm" title={isHidden ? 'Show in the menu' : 'Hide from the menu'} onClick={() => toggleNavShown(key, isHidden)}>
              {isHidden ? <EyeOff /> : <Eye />}
            </button>
          </div>
        )}
      </div>
    )
  }

  const navGroup = (label, links, group) => (
    <div key={label} className="nav-group" title={isFull ? undefined : label}>
      {isFull && <div className="nav-group-title-row"><span className="nav-group-title">{label}</span></div>}
      {links.map((link) => navItem(link, group))}
    </div>
  )

  return (
    <div className="app-root">
      <CommandPalette />
      <div className={`app compact-${compactMode}${editMode ? ' edit-mode' : ''}`}>
        <aside className="sidebar">
          <div className="brand-row">
            <span className="brand">
              <img src="/favicon.svg" alt="" className="brand-mark" />
            </span>
            <div className="brand-actions">
              <button
                className={`btn btn-ghost btn-icon btn-sm ${editMode ? 'active' : ''}`}
                onClick={() => setEditMode(!editMode)}
                aria-pressed={editMode}
                title={editMode ? 'Done' : 'Edit the menu'}
              >
                <Pencil />
              </button>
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
          <nav ref={navRef} className="sidebar-nav" onScroll={checkMore}>
            {more.up && <div className="nav-scroll up"><button onClick={() => scrollNav(-1)} title="Scroll up"><ChevronUp /></button></div>}
            <div ref={navItemsRef} className="sidebar-nav-items">
              {isVisible(homeLink) && !favorites.includes(sectionKey(homeLink.to)) && navItem(homeLink)}
              {favoriteLinks.length > 0 && navGroup('Favorites', favoriteLinks)}
              {visibleGroups.map((g) => navGroup(g.label, g.links, g.label))}
            </div>
            {more.down && <div className="nav-scroll down"><button onClick={() => scrollNav(1)} title="Scroll down"><ChevronDown /></button></div>}
          </nav>
          {!editMode && (
            <button className="sidebar-grip" {...gripProps} aria-label="Width of the menu"
              title={`The menu shows ${COMPACT_NAMES[compactMode]}. Drag, or click for the next width.`}>
              {compactMode === 'icons-1col' ? <ChevronRight /> : <ChevronLeft />}
            </button>
          )}
          {itemMenu && (
            <>
              <div className="menu-backdrop" onClick={() => setItemMenu(null)} onContextMenu={(e) => { e.preventDefault(); setItemMenu(null) }} />
              <div className="menu nav-item-menu" style={{ position: 'fixed', left: itemMenu.x, top: itemMenu.y }}>
                <button className="menu-item" onClick={() => { openBeside(itemMenu.to); setItemMenu(null) }}>
                  <Columns2 size={14} style={{ marginRight: 8, verticalAlign: -2 }} />
                  Open beside
                </button>
                <button className="menu-item" onClick={() => { togglePin(itemMenu.key); setItemMenu(null) }}>
                  <Pin size={14} style={{ marginRight: 8, verticalAlign: -2 }} />
                  {pinned.includes(itemMenu.key) ? 'Unpin' : 'Pin to top'}
                </button>
                <button className="menu-item" onClick={() => { copyLink(itemMenu.key); setItemMenu(null) }}>
                  <Copy size={14} style={{ marginRight: 8, verticalAlign: -2 }} />
                  Copy link
                </button>
                <a className="menu-item" href={itemMenu.to} target="_blank" rel="noreferrer" onClick={() => setItemMenu(null)}>
                  <ExternalLink size={14} style={{ marginRight: 8, verticalAlign: -2 }} />
                  Open in new tab
                </a>
              </div>
            </>
          )}
        </aside>
        <div className="main-wrapper">
          <TopBar />
          <main className="content">
            {/* Boundary sits inside the shell so the sidebar survives a page
                chunk loading in. */}
            <ErrorBoundary resetKey={pathname}>
              <Suspense fallback={<Loading />}>
                <Outlet context={outletContext} />
              </Suspense>
            </ErrorBoundary>
          </main>
          {workspaceName && (
            <div className="status-bar"><span className="status-workspace" title="Current data workspace">{workspaceName}</span></div>
          )}
        </div>
        {beside && <BesidePane to={beside} onChange={openBeside} allowed={allowed} />}
      </div>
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
    </div>
  )
}