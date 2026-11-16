import { ashortApi } from '../api.js'
import { kvGet, kvSet } from './serverStore.js'

// Saved countdown timers are stored on the AShort backend so they keep running (and notify)
// on any page. This watcher is imported by Layout and runs for the app's lifetime.
export const TIMERS_KEY = 'ashort.timers'
export const TIMERS_EVENT = 'ashort-timers-changed'

export function loadTimers() {
  return kvGet(TIMERS_KEY, [])
}

export function saveTimers(list) {
  kvSet(TIMERS_KEY, list)
  window.dispatchEvent(new Event(TIMERS_EVENT))
}

function check() {
  const now = Date.now()
  const list = loadTimers()
  const done = list.filter((t) => t.endsAt && t.endsAt <= now)
  if (done.length === 0) return
  saveTimers(list.map((t) => (done.includes(t) ? { ...t, endsAt: null, left: 0, finished: true } : t)))
  done.forEach((t) => ashortApi.showToast('Timer finished', t.name || 'Timer').catch(() => {}))
}

if (!window.__ashortTimerWatcher) {
  window.__ashortTimerWatcher = setInterval(check, 1000)
}
