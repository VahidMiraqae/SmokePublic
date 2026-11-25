import { ashortApi } from '../api.js'
import { kvGet, kvSet } from './serverStore.js'
import { DAY, todayPrayers, formatTime } from './prayerTimes.js'

// Posts a message to the top bar before each prayer time, per each location's settings.
// Imported by Layout and runs for the app's lifetime. Each moment is announced once, from its trigger until a
// minute after it, so an alert switched on after its trigger still shows.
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

const sent = new Set() // `${card}|${key}|${moment}` already posted in this session

function check() {
  const now = Date.now()
  for (const card of loadCards()) {
    const alerts = alertsOf(card)
    // Today and tomorrow, so an alert due after midnight is not missed.
    const list = [...todayPrayers(card.city, now), ...todayPrayers(card.city, now + 86400000)]
    for (const p of list) {
      const lead = alerts[p.key]
      if (!p.alert || lead == null || p.at === null) continue
      const trigger = p.at - lead * 60000
      const id = `${card.id}|${p.key}|${p.at}`
      if (trigger <= now && now < p.at + 60000 && !sent.has(id)) {
        sent.add(id)
        const time = formatTime(p.at, card.city.tz)
        const left = Math.ceil((p.at - now) / 60000)
        const text = left > 0 ? `${left} دقیقه تا ${p.name} · ${time}` : `${p.name} · ${time}`
        ashortApi.postTopbar(text, 'info').catch(() => {})
      }
    }
  }
}

if (!window.__ashortPrayerWatcher) {
  window.__ashortPrayerWatcher = setInterval(check, 15000)
}
