// The numbers on the Downloads page.

export function bytes(n) {
  const units = ['B', 'KB', 'MB', 'GB', 'TB']
  let i = 0
  while (n >= 1024 && i < units.length - 1) { n /= 1024; i++ }
  return `${i === 0 ? n : n.toFixed(n >= 10 ? 0 : 1)} ${units[i]}`
}

// Whole percent, never 100 before the last byte; null while the size is unknown.
export const percent = (d) => (d.total ? Math.min(d.received >= d.total ? 100 : 99, Math.floor((d.received / d.total) * 100)) : null)

// Bytes per second per download, from the samples of the last few seconds. `samples` is Map(id -> [{ at, received }])
// and is updated in place.
export function speeds(samples, items, at, span = 5000) {
  const out = {}
  for (const id of [...samples.keys()]) if (!items.some((d) => d.id === id && d.state === 'Downloading')) samples.delete(id)
  for (const d of items) {
    if (d.state !== 'Downloading') continue
    // Fewer bytes than before: it started over.
    const old = (samples.get(d.id) ?? []).filter((s) => at - s.at <= span && s.received <= d.received)
    if (old.length > 0 && at > old[0].at) out[d.id] = ((d.received - old[0].received) * 1000) / (at - old[0].at)
    samples.set(d.id, [...old, { at, received: d.received }])
  }
  return out
}

// Time left as text, or '' when it cannot be told.
export function timeLeft(d, speed) {
  if (!d.total || !speed) return ''
  const s = Math.ceil((d.total - d.received) / speed)
  if (s < 60) return `${s} s left`
  if (s < 3600) return `${Math.ceil(s / 60)} min left`
  const m = Math.ceil(s / 60)
  return `${Math.floor(m / 60)} h ${m % 60} min left`
}
