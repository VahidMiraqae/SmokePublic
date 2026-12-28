import { useEffect, useState } from 'react'
import { clockParts } from '../lib/clockText.js'

// The date and time in the top bar and the dock. It looks every second, and draws only when the text changed.
export default function BarClock({ settings, vertical = false, className }) {
  const read = () => { const p = clockParts(new Date(), settings); return [vertical ? p.stacked : p.text, p.title].join('\u0000') }
  const [, setShown] = useState(read)
  useEffect(() => {
    const id = setInterval(() => setShown(read()), 1000)
    return () => clearInterval(id)
  })
  const [text, title] = read().split('\u0000')
  return <span className={className} title={title}>{text}</span>
}
