// Prayer times are calculated by the backend (Data/PrayerTimes.cs, served at /api/prayer/day).
// This module holds the display order and the small time-zone helpers the page needs.

// Day order. `prayer` marks the five prayers (styled as prayers; the others are styled muted).
// `alert` marks entries the user can get a top bar alert for; all of them can.
export const DAY = [
  { key: 'imsak', name: 'امساک', prayer: false, alert: true },
  { key: 'fajr', name: 'اذان صبح', prayer: true, alert: true },
  { key: 'sunrise', name: 'طلوع', prayer: false, alert: true },
  { key: 'dhuhr', name: 'اذان ظهر', prayer: true, alert: true },
  { key: 'asr', name: 'اذان عصر', prayer: true, alert: true },
  { key: 'sunset', name: 'غروب', prayer: false, alert: true },
  { key: 'maghrib', name: 'اذان مغرب', prayer: true, alert: true },
  { key: 'isha', name: 'اذان عشا', prayer: true, alert: true },
  { key: 'midnight', name: 'نیمه شب', prayer: false, alert: true },
]

// Calendar date {y, m, d} of an instant in a time zone.
export function localDate(ms, tz) {
  const p = Object.fromEntries(new Intl.DateTimeFormat('en-CA', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit' })
    .formatToParts(ms).map((x) => [x.type, x.value]))
  return { y: +p.year, m: +p.month, d: +p.day }
}

export function formatTime(ms, tz) {
  if (ms === null) return '—'
  return new Intl.DateTimeFormat('en-GB', { timeZone: tz, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(ms)
}

// Instants for the city's calendar date `date` ({y, m, d}) and the day after: { today, tomorrow }, each keyed as DAY.
export async function fetchPrayerDays(city, date) {
  const q = new URLSearchParams({ lat: city.lat, lon: city.lon, y: date.y, m: date.m, d: date.d })
  const res = await fetch(`/api/prayer/day?${q}`)
  if (!res.ok) throw new Error('Prayer times failed.')
  return res.json()
}
