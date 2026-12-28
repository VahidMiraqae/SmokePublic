import { toneColor } from '../lib/usagePlanner.js'

// How much is used, with a mark where it would be at an even pace. Past the mark is too fast.
export default function UsageBar({ used, pace, tone }) {
  return (
    <div className="usage-bar" role="img" aria-label={`${used.toFixed(0)}% used, on pace ${pace.toFixed(0)}%`}
      title={`Used ${used.toFixed(0)}% · on pace ${pace.toFixed(0)}%`}>
      <div className="usage-bar-fill" style={{ width: `${used}%`, background: toneColor[tone] }} />
      <div className="usage-bar-pace" style={{ left: `${pace}%` }} />
    </div>
  )
}
