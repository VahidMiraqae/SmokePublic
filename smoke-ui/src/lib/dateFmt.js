// Small date formatting helpers for the Turns pages.

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec']

function parse(v) {
  if (!v) return null
  const d = new Date(v)
  return Number.isNaN(d.getTime()) ? null : d
}

export function fmtDate(v) {
  const d = parse(v)
  return d ? `${MONTHS[d.getMonth()]} ${d.getDate()}` : '—'
}

export function fmtRange(start, end) {
  const s = parse(start)
  const e = parse(end)
  if (!s) return '—'
  if (!e) return fmtDate(start)
  const endDay = new Date(e)
  endDay.setHours(0, 0, 0, 0)
  if (s.getMonth() === endDay.getMonth()) {
    return s.getDate() === endDay.getDate()
      ? `${MONTHS[s.getMonth()]} ${s.getDate()}`
      : `${MONTHS[s.getMonth()]} ${s.getDate()}–${endDay.getDate()}`
  }
  return `${fmtDate(start)}–${fmtDate(end)}`
}

export function fmtSince(v) {
  const d = parse(v)
  return d ? `since ${fmtDate(v)}` : '—'
}

export function fmtDateTime(v) {
  const d = parse(v)
  if (!d) return '—'
  const hh = String(d.getHours()).padStart(2, '0')
  const mm = String(d.getMinutes()).padStart(2, '0')
  return `${fmtDate(v)} ${hh}:${mm}`
}

// A moment the server stored in UTC, in the local time and format of this computer. Older rows carry no "Z".
export function fmtUtc(v) {
  if (!v) return '—'
  const d = parse(/(Z|[+-]\d\d:\d\d)$/.test(v) ? v : `${v}Z`)
  return d ? d.toLocaleString([], { dateStyle: 'medium', timeStyle: 'short' }) : '—'
}

export function todayInputValue() {
  const d = new Date()
  const mm = String(d.getMonth() + 1).padStart(2, '0')
  const dd = String(d.getDate()).padStart(2, '0')
  return `${d.getFullYear()}-${mm}-${dd}`
}
