// Prayer times as published by the Tehran University Geophysics Institute (انجمن/مؤسسه ژئوفیزیک دانشگاه تهران),
// computed locally from latitude and longitude.
// Imsak: 10 min before Fajr. Fajr: sun 17.7° below horizon. Sunrise/sunset: sun 0.833° below horizon.
// Dhuhr: solar noon. Asr: shadow = object + noon shadow (factor 1). Maghrib: sun 4.5° below horizon.
// Isha: sun 14° below horizon. Midnight: halfway between Maghrib and the next Fajr.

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

const rad = Math.PI / 180

// Low-precision solar declination and equation of time for a Julian day (accurate to well under a minute).
function sun(jd) {
  const T = (jd - 2451545) / 36525
  const L0 = (280.46646 + T * (36000.76983 + T * 0.0003032)) % 360
  const M = (357.52911 + T * (35999.05029 - 0.0001537 * T)) * rad
  const e = 0.016708634 - T * (0.000042037 + 0.0000001267 * T)
  const C = Math.sin(M) * (1.914602 - T * (0.004817 + 0.000014 * T)) + Math.sin(2 * M) * (0.019993 - 0.000101 * T) + Math.sin(3 * M) * 0.000289
  const omega = 125.04 - 1934.136 * T
  const lambda = (L0 + C - 0.00569 - 0.00478 * Math.sin(omega * rad)) * rad
  const eps0 = 23 + (26 + (21.448 - T * (46.815 + T * (0.00059 - T * 0.001813))) / 60) / 60
  const eps = (eps0 + 0.00256 * Math.cos(omega * rad)) * rad
  const decl = Math.asin(Math.sin(eps) * Math.sin(lambda))
  const y = Math.tan(eps / 2) ** 2
  const L0r = L0 * rad
  const eqt = 4 * (y * Math.sin(2 * L0r) - 2 * e * Math.sin(M) + 4 * e * y * Math.sin(M) * Math.cos(2 * L0r)
    - 0.5 * y * y * Math.sin(4 * L0r) - 1.25 * e * e * Math.sin(2 * M)) / rad // minutes
  return { decl, eqt }
}

// Minutes after the solar noon at which the sun reaches altitude `alt` (degrees), or null if it never does.
function halfArc(alt, lat, decl) {
  const v = (Math.sin(alt * rad) - Math.sin(lat * rad) * Math.sin(decl)) / (Math.cos(lat * rad) * Math.cos(decl))
  return v < -1 || v > 1 ? null : (Math.acos(v) / rad) * 4
}

// Event times in minutes after UTC midnight of the calendar date y-m-d.
function dayMinutes(lat, lon, y, m, d) {
  const jd = Date.UTC(y, m - 1, d, 12) / 86400000 + 2440587.5
  const { decl, eqt } = sun(jd)
  const noon = 720 - 4 * lon - eqt
  const asrAlt = Math.atan(1 / (1 + Math.abs(Math.tan(lat * rad - decl)))) / rad
  const before = (alt) => { const h = halfArc(alt, lat, decl); return h === null ? null : noon - h }
  const after = (alt) => { const h = halfArc(alt, lat, decl); return h === null ? null : noon + h }
  return {
    fajr: before(-17.7),
    sunrise: before(-0.833),
    dhuhr: noon,
    asr: after(asrAlt),
    sunset: after(-0.833),
    maghrib: after(-4.5),
    isha: after(-14),
  }
}

// Instants (ms since epoch, UTC) for the calendar date y-m-d at the given place, keyed as DAY.
export function prayerInstants(lat, lon, y, m, d) {
  const t = dayMinutes(lat, lon, y, m, d)
  const base = Date.UTC(y, m - 1, d)
  const at = (min) => (min === null ? null : base + Math.round(min * 60000))
  const nd = new Date(Date.UTC(y, m - 1, d + 1))
  const ny = nd.getUTCFullYear(), nm = nd.getUTCMonth() + 1, ndd = nd.getUTCDate()
  const nextFajr = dayMinutes(lat, lon, ny, nm, ndd).fajr
  const maghrib = at(t.maghrib)
  const nextFajrMs = nextFajr === null ? null : Date.UTC(ny, nm - 1, ndd) + Math.round(nextFajr * 60000)
  return {
    imsak: at(t.fajr === null ? null : t.fajr - 10),
    fajr: at(t.fajr),
    sunrise: at(t.sunrise),
    dhuhr: at(t.dhuhr),
    asr: at(t.asr),
    sunset: at(t.sunset),
    maghrib,
    isha: at(t.isha),
    midnight: maghrib === null || nextFajrMs === null ? null : Math.round((maghrib + nextFajrMs) / 2),
  }
}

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

// Today's entries in the city's time zone, as [{ key, name, prayer, alert, at }] in day order.
export function todayPrayers(city, nowMs) {
  const { y, m, d } = localDate(nowMs, city.tz)
  const t = prayerInstants(city.lat, city.lon, y, m, d)
  return DAY.map((p) => ({ ...p, at: t[p.key] }))
}
