import { kvGet, kvSet } from './serverStore.js'
import { CLOCK_KEYS } from './barClock.js'

// Which shortcuts appear in the top bar: ids stored on the backend, shared
// between the Shortcuts page and the bar through a window event.
const KEY = 'smoke.topbar.shortcuts'
const ALIGN_KEY = 'smoke.topbar.align'
// The dock is a window of its own on this PC, so its own list and its own display choice are kept apart
// from the chip strip's. Both are read by the dock page, which is a separate window and cannot hear the event.
const DOCK_KEY = 'smoke.topbar.dock.shortcuts'
const DOCK_DISPLAY_KEY = 'smoke.topbar.dock.display'
const DOCK_ITEM_DISPLAY_KEY = 'smoke.topbar.dock.itemDisplay'
const EVENT = 'smoke-topbar-changed'

export function getTopbarIds() {
  const v = kvGet(KEY, [])
  return Array.isArray(v) ? v : []
}

export function toggleTopbarId(id) {
  const ids = getTopbarIds()
  const next = ids.includes(id) ? ids.filter((x) => x !== id) : [...ids, id]
  kvSet(KEY, next)
  window.dispatchEvent(new Event(EVENT))
}

export function moveTopbarId(id, beforeId) {
  const ids = getTopbarIds().filter((x) => x !== id)
  const at = ids.indexOf(beforeId)
  ids.splice(at < 0 ? ids.length : at, 0, id)
  kvSet(KEY, ids)
  window.dispatchEvent(new Event(EVENT))
}

// Where the pinned shortcuts sit in the bar: left, center or right.
export function getTopbarAlign() {
  const v = kvGet(ALIGN_KEY, 'left')
  return v === 'center' || v === 'right' ? v : 'left'
}

export function setTopbarAlign(align) {
  kvSet(ALIGN_KEY, align)
  window.dispatchEvent(new Event(EVENT))
}

// Something else the top bar shows was changed (its items in Settings).
export function notifyTopbarChanged() {
  window.dispatchEvent(new Event(EVENT))
}

export function onTopbarChanged(fn) {
  window.addEventListener(EVENT, fn)
  return () => window.removeEventListener(EVENT, fn)
}

// Which shortcuts sit in the dock. The dock page reads them on a timer rather than through the event,
// because it is a window of its own.
export function getDockIds() {
  const v = kvGet(DOCK_KEY, [])
  return Array.isArray(v) ? v : []
}

export function toggleDockId(id) {
  const ids = getDockIds()
  const next = ids.includes(id) ? ids.filter((x) => x !== id) : [...ids, id]
  kvSet(DOCK_KEY, next)
  window.dispatchEvent(new Event(EVENT))
}

// What a dock shortcut shows: its icon, its icon and its name, or only its name.
export function getDockDisplay() {
  const v = kvGet(DOCK_DISPLAY_KEY, 'both')
  return v === 'icon' || v === 'name' ? v : 'both'
}

export function setDockDisplay(display) {
  kvSet(DOCK_DISPLAY_KEY, display)
  window.dispatchEvent(new Event(EVENT))
}

// What one dock shortcut shows on its own, overriding the dock-wide choice: a map of shortcut id to
// icon, name or both. An id without an entry follows the dock-wide choice.
export function getDockItemDisplay() {
  const v = kvGet(DOCK_ITEM_DISPLAY_KEY, {})
  const out = {}
  if (v !== null && typeof v === 'object' && !Array.isArray(v))
    for (const [id, mode] of Object.entries(v))
      if (mode === 'icon' || mode === 'name' || mode === 'both') out[id] = mode
  return out
}

export function setDockItemDisplay(id, mode) {
  kvSet(DOCK_ITEM_DISPLAY_KEY, { ...getDockItemDisplay(), [id]: mode })
  window.dispatchEvent(new Event(EVENT))
}

// The dock keys, for the dock page to pull the latest values from the backend.
export const DOCK_KEYS = [DOCK_KEY, DOCK_DISPLAY_KEY, DOCK_ITEM_DISPLAY_KEY, ...CLOCK_KEYS]
