import { kvGet, kvSet } from './serverStore.js'
import { clockParts, readClock } from './clockText.js'

// The date and time in the top bar and the dock. Both show it the same way; each has its own switch in Settings.
const KEY = 'smoke.topbar.clock'
// The owners turned off for the dock, written by the backend (TopBarStore.cs).
const MUTED_KEY = 'smoke.topbar.muted'
const EVENT = 'smoke-topbar-clock-changed'

export const CLOCK_OWNER = 'clock'
export { clockParts }

export const getClock = () => readClock(kvGet(KEY, null))

export function setClock(settings) {
  kvSet(KEY, settings)
  window.dispatchEvent(new Event(EVENT))
}

export function onClockChanged(fn) {
  window.addEventListener(EVENT, fn)
  return () => window.removeEventListener(EVENT, fn)
}

export function isDockClockShown() {
  const muted = kvGet(MUTED_KEY, [])
  return !(Array.isArray(muted) && muted.includes(CLOCK_OWNER))
}

// The keys the dock pulls on its timer, because it is a window of its own.
export const CLOCK_KEYS = [KEY, MUTED_KEY]
