// A moment stored as ISO text, as <input type="datetime-local"> shows and returns it: the time of this computer,
// without a zone. Empty for no moment, and for text that is not one.
export function toLocalInput(iso) {
  const d = iso ? new Date(iso) : null
  if (!d || Number.isNaN(d.getTime())) return ''
  const two = (n) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${two(d.getMonth() + 1)}-${two(d.getDate())}T${two(d.getHours())}:${two(d.getMinutes())}`
}

export function fromLocalInput(value) {
  return value ? new Date(value).toISOString() : ''
}
