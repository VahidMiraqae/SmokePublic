import { dataApi, lanApi } from '../api.js'

// App data lives on the Smoke backend (%LocalAppData%\Smoke\data), not in the
// browser. initStore() loads everything once before the UI renders; reads are
// then synchronous from memory and writes go to the server (debounced).
// Keys that used to live in the browser. A plain name means the browser copy had the same name; a pair is
// [server key, old browser name] for the ones that were renamed on the way in.
const MIGRATE = [
  'smoke.timers', 'smoke.todos', 'smoke.topbar.shortcuts', 'smoke.clocks.zones',
  'smoke.clocks.format', 'smoke.clocks.tab', 'smoke.stopwatches', 'smoke.http.saved', 'smoke.snippets',
  'smoke.smtp.form',
  ['smoke.multitask', 'smoke.workspaces'], // the Multitask page's panes, named after the page rather than after the data workspaces
]

// The server key of a migration entry, and the browser name its value was read from.
const serverKey = (entry) => (Array.isArray(entry) ? entry[0] : entry)
const oldKey = (entry) => (Array.isArray(entry) ? entry[1] : entry)

const cache = {}
const timers = {}
const tags = {}               // key -> version tag from the load or the last save; sent as If-Match
const pending = {}            // key -> value not yet confirmed by the server
const retries = {}            // key -> retry timer after a failed save
const attempts = {}           // key -> failed saves in a row, for the retry delay
const saving = {}             // key -> true while a save is in flight
const blocked = {}            // key -> true after a version conflict; nothing more is written for it until reload
const failed = new Set()      // keys whose last save failed
const localCopies = new Map() // migrated keys: server key -> the browser name it came from, removed once the server confirms the value

// Rejects when the backend cannot be reached; main.jsx then shows an offline message instead of the app.
// Keys a LAN visitor may read. The full key list is denied to them, so these are fetched one by one.
// [key, section] pairs. A LAN visitor reads only the keys of sections the user shared.
const BASE_LAN_KEYS = [
  ['smoke.usage', 'usage'], ['smoke.todos', 'todos'], ['smoke.snippets', 'snippets'], ['smoke.timers', 'timetracker'],
  ['smoke.topbar.shortcuts', 'shortcuts'], ['smoke.stopwatches', 'clocks'], ['smoke.clocks.zones', 'clocks'],
  ['smoke.clocks.format', 'clocks'], ['smoke.clocks.tab', 'clocks'], ['smoke.http.saved', 'http'],
  ['smoke.smtp.form', 'smtp'], ['smoke.smtp.profiles', 'smtp'], ['smoke.smtp.active', 'smtp'],
]

// Smoke-only keys come from extras/registry.jsx (none in SmokePublic).
const extra = Object.values(import.meta.glob('../extras/registry.jsx', { eager: true }))[0] ?? {}
const LAN_KEYS = [...BASE_LAN_KEYS, ...(extra.extraLanKeys ?? [])]

export async function initStore() {
  if (!['localhost', '127.0.0.1'].includes(location.hostname)) {
    const { allowed } = await lanApi.allowed().catch(() => ({ allowed: [] }))
    await Promise.all(LAN_KEYS.filter(([, section]) => allowed.includes(section)).map(async ([key]) => {
      try {
        const { value, tag } = await dataApi.getVersioned(key)
        cache[key] = value
        tags[key] = tag
      } catch { /* not shared, or absent */ }
    }))
    return
  }
  Object.assign(cache, await dataApi.getAll())
  // Versions are read once, at load. A later save is refused if another window changed the value since then.
  // A key that cannot be read gets no version; the server refuses writes to such a key anyway.
  const keys = [...new Set([...Object.keys(cache), ...MIGRATE.map(serverKey)])]
  const versions = await Promise.allSettled(keys.map((key) => dataApi.getVersioned(key)))
  versions.forEach((v, i) => { if (v.status === 'fulfilled') tags[keys[i]] = v.value.tag })
  for (const entry of MIGRATE) {
    const key = serverKey(entry), from = oldKey(entry)
    const old = localStorage.getItem(from)
    if (old === null) continue
    if (key in cache) { localStorage.removeItem(from); continue } // the server already has data for this key
    let value
    try { value = JSON.parse(old) } catch { localStorage.removeItem(from); continue } // unreadable old value
    kvSet(key, value)
    localCopies.set(key, from) // the old copy is removed only after the server confirms the save
  }
}

// Replaces the in-memory value without saving it; used after a versioned write has been saved.
export function kvReplace(key, value) {
  cache[key] = value
}

export function kvGet(key, fallback) {
  return key in cache && cache[key] !== null ? cache[key] : fallback
}

// Pulls a value that another writer (another window, or an API call such as /api/usage/report) saved after this
// page loaded. Skipped while this page has a change of its own waiting or in flight, so nothing it typed is lost.
// Resolves true when the cached value was replaced.
export async function kvRefresh(key) {
  if (key in pending || saving[key] || blocked[key]) return false
  try {
    const { value, tag } = await dataApi.getVersioned(key)
    if (key in pending || saving[key] || tag === tags[key]) return false // changed here meanwhile, or nothing new
    cache[key] = value
    tags[key] = tag
    return true
  } catch {
    return false // offline right now; the next refresh tries again
  }
}

// Saves a value and waits for the server to confirm it; throws when it did not. For a change something else depends on,
// such as restoring from the trash: kvSet returns before anything is saved, so the trash copy could be deleted while the
// save still fails. `change` gets the stored value, so a change another window saved meanwhile is kept.
export async function kvUpdate(key, change, fallback = null) {
  // One writer per key: a save already on its way would come back as a conflict with this one.
  while (saving[key]) await new Promise((resolve) => setTimeout(resolve, 50))
  saving[key] = true
  try {
    for (let attempt = 0; attempt < 5; attempt++) {
      const { value, tag } = await dataApi.getVersioned(key)
      // An edit of this page that was not sent yet comes first, and is saved together with the change.
      const unsent = pending[key]
      const next = change(unsent ?? value ?? fallback)
      try {
        const saved = await dataApi.putVersioned(key, next, tag)
        if (pending[key] === unsent) delete pending[key]
        cache[key] = next
        tags[key] = saved.tag
        return next
      } catch (e) {
        if (e.status !== 412) throw e
      }
    }
    throw new Error('This data kept changing. Try again.')
  } finally {
    saving[key] = false
    if (key in pending) save(key)
  }
}

export function kvSet(key, value) {
  cache[key] = value
  pending[key] = value
  clearTimeout(timers[key])
  timers[key] = setTimeout(() => save(key), 300)
}

// Records a save the server confirmed: the new version, the pending value cleared unless a newer one arrived,
// the old browser copy removed for migrated keys, and a recovery notice when saves had been failing.
function confirmSaved(key, value, tag) {
  tags[key] = tag
  attempts[key] = 0
  if (pending[key] === value) delete pending[key]
  const fromBrowser = localCopies.get(key)
  if (fromBrowser !== undefined) {
    localCopies.delete(key)
    localStorage.removeItem(fromBrowser)
  }
  if (failed.delete(key) && failed.size === 0) notify('Changes saved.', 'success')
}

async function save(key) {
  clearTimeout(retries[key])
  if (saving[key] || blocked[key] || !(key in pending)) return
  // A visitor on the local network gets a read-only view: the backend refuses every write from another machine, so a
  // change made here could only fail. The value stays on screen for the rest of this page's life.
  if (!['localhost', '127.0.0.1'].includes(location.hostname)) { delete pending[key]; return }
  saving[key] = true
  const value = pending[key]
  let saved = false
  try {
    const { tag } = await dataApi.putVersioned(key, value, tags[key])
    confirmSaved(key, value, tag)
    saved = true
  } catch (err) {
    if (err.status === 412) {
      blocked[key] = true
      failed.delete(key)
      askToReload()
    } else {
      const retryable = !err.status || err.status >= 500
      const reason = (err.status ? err.message : 'Smoke is not responding').replace(/\.?$/, '.')
      if (failed.size === 0) notify(`Couldn't save. ${reason}${retryable ? ' Retrying…' : ''}`, 'error')
      failed.add(key)
      if (retryable) {
        attempts[key] = (attempts[key] || 0) + 1
        retries[key] = setTimeout(() => save(key), Math.min(30000, 1000 * 2 ** (attempts[key] - 1)))
      }
    }
  } finally {
    saving[key] = false
  }
  // A newer value was set while this save was in flight.
  if (saved && key in pending) save(key)
}

// A version conflict means another window saved this data after this page loaded. Saving over it would lose that
// change, so nothing more is written for the key until the page reloads.
function askToReload() {
  // The message stays until it is answered; a page that keeps saving does not add another one.
  notify('Not saved: this data was changed in another window. Reload to see the latest version; unsaved changes here are lost.',
    'error', { label: 'Reload', onClick: () => location.reload() })
}

// Shown as a toast by Toast.jsx. This module runs outside React, so it reports through an event.
function notify(message, type, action) {
  window.dispatchEvent(new CustomEvent('smoke:notice', { detail: { message, type, action } }))
}

// Changes still waiting when the page closes are sent with keepalive, so the request outlives the page.
window.addEventListener('pagehide', () => {
  for (const key of Object.keys(pending)) {
    if (blocked[key] || saving[key]) continue
    const value = pending[key]
    // The page can come back from the back/forward cache, so a flushed save is recorded like any other.
    dataApi.putVersioned(key, value, tags[key], { keepalive: true }).then(({ tag }) => confirmSaved(key, value, tag), () => {})
  }
})
