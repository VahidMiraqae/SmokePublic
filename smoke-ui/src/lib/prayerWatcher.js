import { kvGet, kvSet } from './serverStore.js'
import { DAY } from './prayerTimes.js'

// Saved locations and their alert settings. The top bar alerts are sent by the backend (Data/PrayerIndicators.cs).
export const PRAYER_KEY = 'ashort.prayer' // single location, before multiple locations were added
export const CARDS_KEY = 'ashort.prayer.cards'

// Minutes before a prayer to alert; null means no alert for that prayer.
export const LEAD_OPTIONS = [null, 0, 5, 10, 15, 30]

// Per-prayer alerts: { fajr: 10, dhuhr: null, ... }. Settings saved before per-prayer alerts had a single
// `notify` flag; that flag now means "alert at the time" for every prayer.
export function alertsOf(settings) {
  if (settings.alerts) return settings.alerts
  if (!settings.notify) return {}
  return Object.fromEntries(DAY.filter((p) => p.alert).map((p) => [p.key, 0]))
}

// Locations: [{ id, city: { name, region, lat, lon, tz }, alerts }]. A saved single location is carried over.
export function loadCards() {
  const cards = kvGet(CARDS_KEY, null)
  if (Array.isArray(cards)) return cards
  const old = kvGet(PRAYER_KEY, null)
  return old && old.city ? [{ id: 'main', city: old.city, alerts: alertsOf(old) }] : []
}

export function saveCards(cards) {
  kvSet(CARDS_KEY, cards)
}

