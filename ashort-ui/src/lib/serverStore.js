import { dataApi } from '../api.js'

// App data lives on the AShort backend (%LocalAppData%\AShort\data), not in the
// browser. initStore() loads everything once before the UI renders; reads are
// then synchronous from memory and writes go to the server (debounced).
const MIGRATE = [
  'ashort.timers', 'ashort.todos', 'ashort.topbar.shortcuts', 'ashort.clocks.zones',
  'ashort.clocks.format', 'ashort.clocks.tab', 'ashort.stopwatches', 'ashort.http.saved', 'ashort.snippets',
]

const cache = {}
const timers = {}

export async function initStore() {
  try { Object.assign(cache, await dataApi.getAll()) } catch { /* backend unreachable: start empty */ }
  for (const key of MIGRATE) {
    const old = localStorage.getItem(key)
    if (old === null) continue
    if (!(key in cache)) {
      try { kvSet(key, JSON.parse(old)) } catch { /* ignore bad value */ }
    }
    localStorage.removeItem(key)
  }
}

export function kvGet(key, fallback) {
  return key in cache && cache[key] !== null ? cache[key] : fallback
}

export function kvSet(key, value) {
  cache[key] = value
  clearTimeout(timers[key])
  timers[key] = setTimeout(() => dataApi.put(key, value).catch(() => {}), 300)
}
