import { kvGet, kvSet } from './serverStore.js'

// Which shortcuts appear in the top bar: ids stored on the backend, shared
// between the Shortcuts page and the bar through a window event.
const KEY = 'smoke.topbar.shortcuts'
const ALIGN_KEY = 'smoke.topbar.align'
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

export function onTopbarChanged(fn) {
  window.addEventListener(EVENT, fn)
  return () => window.removeEventListener(EVENT, fn)
}
