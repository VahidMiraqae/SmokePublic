import { fmt } from './common.jsx'

// Line plot as inline SVG for one series. Non-finite points are skipped and the
// zero line is drawn when it falls inside the range. Pass xs and ys of equal length.
export default function Plot({ xs, ys, xLabel = '', yLabel = '' }) {
  const W = 640
  const H = 240
  const P = 30
  const pts = xs.map((x, i) => [x, ys[i]]).filter(([x, y]) => Number.isFinite(x) && Number.isFinite(y))
  if (pts.length < 2) return <p className="text-error eng-msg">Nothing to plot in this range.</p>

  const xmin = Math.min(...pts.map((p) => p[0]))
  const xmax = Math.max(...pts.map((p) => p[0]))
  let ymin = Math.min(...pts.map((p) => p[1]))
  let ymax = Math.max(...pts.map((p) => p[1]))
  if (ymax === ymin) {
    ymin -= 1
    ymax += 1
  }
  const sx = (x) => P + ((x - xmin) / (xmax - xmin || 1)) * (W - 2 * P)
  const sy = (y) => H - P - ((y - ymin) / (ymax - ymin)) * (H - 2 * P)
  const d = pts.map(([x, y], i) => `${i === 0 ? 'M' : 'L'}${sx(x).toFixed(1)} ${sy(y).toFixed(1)}`).join(' ')

  return (
    <svg className="eng-plot" viewBox={`0 0 ${W} ${H}`} role="img" aria-label={yLabel || 'Graph'}>
      {ymin < 0 && ymax > 0 && <line x1={P} x2={W - P} y1={sy(0)} y2={sy(0)} className="eng-axis" />}
      <path d={d} className="eng-curve" />
      <text x={P} y={H - 8} className="eng-tick">
        {fmt(xmin, 3)}
      </text>
      <text x={W - P} y={H - 8} textAnchor="end" className="eng-tick">
        {fmt(xmax, 3)}
      </text>
      <text x={4} y={P + 4} className="eng-tick">
        {fmt(ymax, 3)}
      </text>
      <text x={4} y={H - P} className="eng-tick">
        {fmt(ymin, 3)}
      </text>
      {xLabel && (
        <text x={W / 2} y={H - 8} textAnchor="middle" className="eng-tick">
          {xLabel}
        </text>
      )}
      {yLabel && (
        <text x={P} y={14} className="eng-tick">
          {yLabel}
        </text>
      )}
    </svg>
  )
}
