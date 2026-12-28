// What the date and time in the top bar and the dock say. No storage in here, so it can be tested on its own.

const ENGLISH = 'en-GB'
export const DATES = {
  none: { label: 'No date' },
  weekday: { label: 'Weekday, day and month', options: { weekday: 'short', day: 'numeric', month: 'short' } },
  short: { label: 'Day and month', options: { day: 'numeric', month: 'short' } },
  full: { label: 'Day, month and year', options: { day: 'numeric', month: 'short', year: 'numeric' } },
  iso: { label: 'Year-month-day', options: { year: 'numeric', month: '2-digit', day: '2-digit' }, locale: 'en-CA' },
}
export const TIMES = {
  none: { label: 'No time' },
  h24: { label: '24-hour', options: { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' } },
  h24s: { label: '24-hour with seconds', options: { hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23' } },
  h12: { label: '12-hour', options: { hour: 'numeric', minute: '2-digit', hour12: true } },
}
const DEFAULT = { date: 'weekday', time: 'h24', zone: '' } // no zone: the one this PC uses

const knownZone = (zone) => {
  try { new Intl.DateTimeFormat(ENGLISH, { timeZone: zone }); return true } catch { return false }
}

// The stored choice, with anything missing or unknown replaced. Nothing at all to show is not a choice: the switches do that.
export function readClock(stored) {
  const s = stored !== null && typeof stored === 'object' ? stored : {}
  const date = Object.hasOwn(DATES, s.date) ? s.date : DEFAULT.date
  const time = Object.hasOwn(TIMES, s.time) ? s.time : DEFAULT.time
  const zone = typeof s.zone === 'string' && s.zone && knownZone(s.zone) ? s.zone : ''
  return date === 'none' && time === 'none' ? { date, time: DEFAULT.time, zone } : { date, time, zone }
}

const format = (now, zone, { options, locale }) =>
  new Intl.DateTimeFormat(locale ?? ENGLISH, { ...options, ...(zone ? { timeZone: zone } : {}) }).format(now)

// `text` is one line; `stacked` fits the narrow vertical dock: hours over minutes, or the day over the month.
export function clockParts(now, { date, time, zone }) {
  const place = zone ? zone.split('/').pop().replaceAll('_', ' ') : ''
  const text = [
    date === 'none' ? '' : format(now, zone, DATES[date]).replace(',', ''),
    time === 'none' ? '' : format(now, zone, TIMES[time]),
  ].filter(Boolean).join('  ')
  const stacked = time === 'none'
    ? format(now, zone, DATES.short).split(' ').join('\n')
    : format(now, zone, TIMES[time === 'h12' ? 'h12' : 'h24']).replace(/\s?[ap]m$/i, '').replace(':', '\n')
  const full = format(now, zone, { options: { dateStyle: 'full', timeStyle: 'short' } })
  return { text: place ? `${text}  ${place}` : text, stacked, title: place ? `${full}\n${place}` : full }
}
