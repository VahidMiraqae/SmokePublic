import { Suspense, useEffect, useRef, useState } from 'react'
import { NavLink, Outlet, useLocation } from 'react-router-dom'
import { Sun, Moon, Settings, Star, EyeOff, Palette, Pin, ExternalLink, Copy, Columns2, GripHorizontal, Pencil, Eye, ChevronLeft, ChevronRight, ChevronUp, ChevronDown } from 'lucide-react'
import { homeLink, navGroups, navLinks } from '../sections.js'
import { useUpdate } from '../updates/useUpdate.js'
import { getTheme, applyTheme } from '../theme.js'
import { smokeApi, workspacesApi } from '../api.js'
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
const NAV_EDIT_MODE_KEY = 'smoke.nav.editMode'
const NAV_ORDER_KEY = 'smoke.nav.order'
const SIDEBAR_COMPACT_KEY = 'smoke.sidebar.compact'

// Sidebar compact modes: full width, 2-column icon-only, 1-column minimum
const COMPACT_MODES = ['full', 'icons-2col', 'icons-1col']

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
  // Edit mode: toggles wavy animation and per-item edit controls.
  const [editMode, setEditMode] = useState(() => kvGet(NAV_EDIT_MODE_KEY, false))
  // Nav item order: { groupLabel: [key1, key2, ...] } for custom ordering.
  const [navOrder, setNavOrder] = useState(() => kvGet(NAV_ORDER_KEY, {}))
  // Sidebar compact mode: 'full', 'icons-2col', or 'icons-1col'.
  const [compactMode, setCompactModeState] = useState(() => kvGet(SIDEBAR_COMPACT_KEY, 'full'))
  // Store the compact mode before entering edit mode so we can restore it on exit.
  const prevCompactModeRef = useRef(null)
  // Track hidden state in edit mode without actually hiding items (applied when exiting edit mode)
  const [editHiddenNav, setEditHiddenNav] = useState([])
  // Drag state for reordering nav items.
  const dragItemRef = useRef(null)
  // Drag state for sidebar resize handler.
  const [isDragging, setIsDragging] = useState(false)
  const dragStartXRef = useRef(0)
  const dragStartModeRef = useRef(null)
  // Ref for sidebar nav element to enable scroll buttons.
  const sidebarNavRef = useRef(null)
  // Track whether sidebar nav is scrollable (content overflows container).
  const [isScrollable, setIsScrollable] = useState(false)

  const { update } = useUpdate()
  const { pathname } = useLocation()
  const [workspaceName, setWorkspaceName] = useState('')
  const allowed = useLanNav()
  // In edit mode, show ALL items (ignore hidden state) so user can see and toggle them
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

  // The current data workspace, shown under the brand so the user knows which data is open.
  useEffect(() => {
    workspacesApi.list().then((r) => setWorkspaceName(r.activeName ?? '')).catch(() => {})
    const onChanged = (e) => setWorkspaceName(e.detail ?? '')
    window.addEventListener('workspaces-changed', onChanged)
    return () => window.removeEventListener('workspaces-changed', onChanged)
  }, [])

  // Check if sidebar nav is scrollable (content overflows container).
  useEffect(() => {
    const checkScrollable = () => {
      if (sidebarNavRef.current) {
        const { scrollHeight, clientHeight } = sidebarNavRef.current
        setIsScrollable(scrollHeight > clientHeight)
      }
    }
    
    // Check on mount and after a short delay to ensure content is rendered.
    checkScrollable()
    const timer = setTimeout(checkScrollable, 100)
    
    // Also check when window resizes or content changes.
    window.addEventListener('resize', checkScrollable)
    
    return () => {
      clearTimeout(timer)
      window.removeEventListener('resize', checkScrollable)
    }
  }, [compactMode, editMode]) // Re-check when mode or edit state changes.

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

  // Toggle hidden state in edit mode (doesn't actually hide, just marks for hiding when exiting)
  function toggleEditHidden(key) {
    const isHidden = editHiddenNav.includes(key)
    const next = isHidden ? editHiddenNav.filter((k) => k !== key) : [...editHiddenNav, key]
    setEditHiddenNav(next)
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

  // Toggle edit mode and persist it.
  function toggleEditMode() {
    const next = !editMode
    if (next) {
      // Entering edit mode: store current compact mode and expand to full.
      prevCompactModeRef.current = compactMode
      setCompactModeState('full')
      kvSet(SIDEBAR_COMPACT_KEY, 'full')
      // Initialize editHiddenNav from current hiddenNav
      setEditHiddenNav([...hiddenNav])
    } else {
      // Exiting edit mode: restore previous compact mode.
      if (prevCompactModeRef.current) {
        setCompactModeState(prevCompactModeRef.current)
        kvSet(SIDEBAR_COMPACT_KEY, prevCompactModeRef.current)
        prevCompactModeRef.current = null
      }
      // Apply all changes from editHiddenNav to hiddenNav
      setHiddenNav(editHiddenNav)
      kvSet(NAV_HIDDEN_KEY, editHiddenNav)
    }
    setEditMode(next)
    kvSet(NAV_EDIT_MODE_KEY, next)
  }

  // Reorder nav items within a group via drag-and-drop.
  // Works on the DISPLAYED order (after pinned sorting) so that dragging an item
  // below another actually moves it in the rendered list, not just in raw saved data.
  function reorderNavItems(groupLabel, fromKey, toKey) {
    const group = visibleGroups.find((g) => g.label === groupLabel)
    if (!group) return
    // Use the displayed order (already sorted by custom order + pinned).
    const displayOrder = group.links.map((l) => sectionKey(l.to))
    const fromIdx = displayOrder.indexOf(fromKey)
    const toIdx = displayOrder.indexOf(toKey)
    if (fromIdx === -1 || toIdx === -1) return
    // Move item in the displayed order.
    const [moved] = displayOrder.splice(fromIdx, 1)
    displayOrder.splice(toIdx, 0, moved)
    // Save the new displayed order as the canonical order.
    const nextOrder = { ...navOrder, [groupLabel]: displayOrder }
    setNavOrder(nextOrder)
    kvSet(NAV_ORDER_KEY, nextOrder)
  }

  // Cycle compact mode: full -> icons-2col -> icons-1col -> full.
  function cycleCompactMode() {
    const idx = COMPACT_MODES.indexOf(compactMode)
    const next = COMPACT_MODES[(idx + 1) % COMPACT_MODES.length]
    setCompactModeState(next)
    kvSet(SIDEBAR_COMPACT_KEY, next)
  }

  // Set compact mode directly (used by drag handler).
  function setCompactMode(mode) {
    setCompactModeState(mode)
    kvSet(SIDEBAR_COMPACT_KEY, mode)
  }

  // Handle mouse down on resize handler - start dragging.
  function handleResizeMouseDown(e) {
    e.preventDefault()
    setIsDragging(true)
    dragStartXRef.current = e.clientX
    dragStartModeRef.current = compactMode
    document.addEventListener('mousemove', handleResizeMouseMove)
    document.addEventListener('mouseup', handleResizeMouseUp)
  }

  // Handle mouse move during drag - calculate which mode to switch to.
  function handleResizeMouseMove(e) {
    if (!isDragging) return
    const deltaX = e.clientX - dragStartXRef.current
    const startIdx = COMPACT_MODES.indexOf(dragStartModeRef.current)
    
    // Each step is approximately 80px of drag distance.
    // Dragging left (negative deltaX) reduces width, dragging right increases it.
    const steps = Math.round(deltaX / 80)
    let newIdx = startIdx - steps
    
    // Clamp to valid range.
    newIdx = Math.max(0, Math.min(COMPACT_MODES.length - 1, newIdx))
    
    const newMode = COMPACT_MODES[newIdx]
    if (newMode !== compactMode) {
      setCompactMode(newMode)
    }
  }

  // Handle mouse up - stop dragging. If no significant drag occurred, treat as click.
  function handleResizeMouseUp(e) {
    const deltaX = Math.abs(e.clientX - dragStartXRef.current)
    setIsDragging(false)
    document.removeEventListener('mousemove', handleResizeMouseMove)
    document.removeEventListener('mouseup', handleResizeMouseUp)
    
    // If drag distance was small (< 10px), treat as a click and cycle mode.
    if (deltaX < 10) {
      cycleCompactMode()
    }
  }

  // Scroll sidebar nav up by clicking the up arrow button.
  function scrollNavUp() {
    if (sidebarNavRef.current) {
      sidebarNavRef.current.scrollBy({ top: -100, behavior: 'smooth' })
    }
  }

  // Scroll sidebar nav down by clicking the down arrow button.
  function scrollNavDown() {
    if (sidebarNavRef.current) {
      sidebarNavRef.current.scrollBy({ top: 100, behavior: 'smooth' })
    }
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
      <CommandPalette />
      <div className={`app ${editMode ? 'edit-mode' : ''} compact-${compactMode}`}>
        {/* Sidebar starts at the top of the page */}
        <aside className="sidebar">
          <div className="brand-row">
            <span className="brand">
              <img src="/favicon.svg" alt="" className="brand-mark" />
            </span>
            <div className="flex gap-6">
              {/* Edit mode toggle button */}
              <button
                className={`btn btn-ghost btn-icon btn-sm ${editMode ? 'active' : ''}`}
                onClick={toggleEditMode}
                title={editMode ? 'Exit edit mode' : 'Edit menu items'}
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
          {/* Scroll up button above nav - only show if scrollable */}
          {isScrollable && (
            <button 
              className="sidebar-scroll-btn sidebar-scroll-up"
              onClick={scrollNavUp}
              title="Scroll up menu"
            >
              <ChevronUp size={16} />
            </button>
          )}
          <nav 
            ref={sidebarNavRef}
            className={`sidebar-nav ${editMode ? 'wavy-animation' : ''}`}
          >
            {isVisible(homeLink) && !favorites.includes(sectionKey(homeLink.to)) && (
              <div className={`nav-item-wrapper ${editHiddenNav.includes(sectionKey(homeLink.to)) ? 'edit-hidden' : ''}`} onContextMenu={(e) => openMenu(e, homeLink)}>
                <NavLink to={homeLink.to} end={homeLink.end} style={colors[sectionKey(homeLink.to)] ? { color: colors[sectionKey(homeLink.to)] } : undefined}>
                  <homeLink.icon />
                  {compactMode === 'full' ? homeLink.label : null}
                </NavLink>
                {editMode && (
                  <div className="nav-item-controls">
                    <button
                      className="btn btn-ghost btn-icon btn-sm"
                      title="Set color"
                      onClick={(e) => { e.stopPropagation(); setColorPicker({ key: sectionKey(homeLink.to), label: homeLink.label }) }}
                    >
                      <Palette size={14} />
                    </button>
                    <button
                      className="btn btn-ghost btn-icon btn-sm"
                      title="Add to favorites"
                      onClick={(e) => { e.stopPropagation(); toggleFavorite(sectionKey(homeLink.to)) }}
                    >
                      <Star size={14} />
                    </button>
                    <button
                      className="btn btn-ghost btn-icon btn-sm"
                      title={editHiddenNav.includes(sectionKey(homeLink.to)) ? 'Show item' : 'Hide item'}
                      onClick={(e) => { e.stopPropagation(); toggleEditHidden(sectionKey(homeLink.to)) }}
                    >
                      {editHiddenNav.includes(sectionKey(homeLink.to)) ? <Eye size={14} /> : <EyeOff size={14} />}
                    </button>
                  </div>
                )}
              </div>
            )}
            {favoriteLinks.length > 0 && (
              <div className="nav-group">
                <div className="nav-group-title-row">
                  <span className="nav-group-title">{compactMode === 'full' ? 'Favorites' : ''}</span>
                </div>
                {favoriteLinks.map((link) => {
                  const Icon = link.icon
                  const key = sectionKey(link.to)
                  return (
                    <div key={link.to} className={`nav-item-wrapper ${editHiddenNav.includes(key) ? 'edit-hidden' : ''}`} onContextMenu={(e) => openMenu(e, link)}>
                      <NavLink
                        to={link.to}
                        end={link.end}
                        style={colors[key] ? { color: colors[key] } : undefined}
                        title={compactMode !== 'full' ? link.label : editMode ? `${link.label}` : undefined}
                      >
                        {Icon && <Icon />}
                        {compactMode === 'full' ? link.label : null}
                      </NavLink>
                      {editMode && (
                        <div className="nav-item-controls">
                          <button
                            className="btn btn-ghost btn-icon btn-sm"
                            title="Set color"
                            onClick={(e) => { e.stopPropagation(); setColorPicker({ key, label: link.label }) }}
                          >
                            <Palette size={14} />
                          </button>
                          <button
                            className="btn btn-ghost btn-icon btn-sm"
                            title="Remove from favorites"
                            onClick={(e) => { e.stopPropagation(); toggleFavorite(key) }}
                          >
                            <Star size={14} fill="currentColor" />
                          </button>
                          <button
                            className="btn btn-ghost btn-icon btn-sm"
                            title={editHiddenNav.includes(key) ? 'Show item' : 'Hide item'}
                            onClick={(e) => { e.stopPropagation(); toggleEditHidden(key) }}
                          >
                            {editHiddenNav.includes(key) ? <Eye size={14} /> : <EyeOff size={14} />}
                          </button>
                        </div>
                      )}
                    </div>
                  )
                })}
              </div>
            )}
            {visibleGroups.map((group) => (
              <div key={group.label} className="nav-group">
                <div className="nav-group-title-row">
                  <span className="nav-group-title">{compactMode === 'full' ? group.label : ''}</span>
                </div>
                {group.links.map((link, idx) => {
                  const Icon = link.icon
                  const key = sectionKey(link.to)
                  return (
                    <div
                      key={link.to}
                      className={`nav-item-wrapper ${editHiddenNav.includes(key) ? 'edit-hidden' : ''}`}
                      onContextMenu={(e) => openMenu(e, link)}
                      draggable={editMode}
                      onDragStart={(e) => {
                        if (!editMode) return
                        dragItemRef.current = { groupLabel: group.label, key }
                        e.dataTransfer.effectAllowed = 'move'
                      }}
                      onDragEnter={(e) => {
                        if (!editMode || !dragItemRef.current) return
                        e.currentTarget.classList.add('drag-over')
                      }}
                      onDragLeave={(e) => {
                        e.currentTarget.classList.remove('drag-over')
                      }}
                      onDragOver={(e) => {
                        if (!editMode || !dragItemRef.current) return
                        e.preventDefault()
                        e.dataTransfer.dropEffect = 'move'
                      }}
                      onDrop={(e) => {
                        if (!editMode || !dragItemRef.current) return
                        e.preventDefault()
                        const from = dragItemRef.current
                        if (from.groupLabel === group.label && from.key !== key) {
                          reorderNavItems(group.label, from.key, key)
                        }
                        dragItemRef.current = null
                        e.currentTarget.classList.remove('drag-over')
                      }}
                    >
                      <NavLink
                        to={link.to}
                        end={link.end}
                        style={colors[key] ? { color: colors[key] } : undefined}
                        title={compactMode !== 'full' ? link.label : editMode ? `${link.label} (drag to reorder)` : undefined}
                      >
                        {Icon && <Icon />}
                        {compactMode === 'full' ? link.label : null}
                      </NavLink>
                      {editMode && (
                        <div className="nav-item-controls">
                          <button
                            className="btn btn-ghost btn-icon btn-sm"
                            title="Set color"
                            onClick={(e) => { e.stopPropagation(); setColorPicker({ key, label: link.label }) }}
                          >
                            <Palette size={14} />
                          </button>
                          <button
                            className="btn btn-ghost btn-icon btn-sm"
                            title={favorites.includes(key) ? 'Remove from favorites' : 'Add to favorites'}
                            onClick={(e) => { e.stopPropagation(); toggleFavorite(key) }}
                          >
                            <Star size={14} fill={favorites.includes(key) ? 'currentColor' : 'none'} />
                          </button>
                          <button
                            className="btn btn-ghost btn-icon btn-sm"
                            title={editHiddenNav.includes(key) ? 'Show item' : 'Hide item'}
                            onClick={(e) => { e.stopPropagation(); toggleEditHidden(key) }}
                          >
                            {editHiddenNav.includes(key) ? <Eye size={14} /> : <EyeOff size={14} />}
                          </button>
                        </div>
                      )}
                    </div>
                  )
                })}
              </div>
            ))}
          </nav>
          {/* Scroll down button below nav - only show if scrollable */}
          {isScrollable && (
            <button 
              className="sidebar-scroll-btn sidebar-scroll-down"
              onClick={scrollNavDown}
              title="Scroll down menu"
            >
              <ChevronDown size={16} />
            </button>
          )}
          {/* Compact mode handler at mid-height - supports both click and drag */}
          <div
            className={`sidebar-resize-handler ${isDragging ? 'dragging' : ''}`}
            onMouseDown={handleResizeMouseDown}
            title={`Sidebar: ${compactMode === 'full' ? 'Full (icons + captions)' : compactMode === 'icons-2col' ? '2-column icons' : '1-column icons'} (click to cycle, drag to resize)`}
          >
            {compactMode === 'icons-1col' ? <ChevronRight size={16} /> : <ChevronLeft size={16} />}
          </div>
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
        {/* Main content area with topbar */}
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
          {/* Status bar at bottom of main area */}
          <div className="status-bar">
            {workspaceName && <span className="status-workspace" title="Current data workspace">{workspaceName}</span>}
          </div>
        </div>
      </div>
      {beside && <BesidePane to={beside} onChange={openBeside} allowed={allowed} />}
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