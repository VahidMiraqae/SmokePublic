// Spring-mass diagram in the style of the Meriam & Kraige figures: a spring, a block,
// an optional equilibrium line and an axis arrow for the coordinate used in the problem.

// Zig-zag points along the segment (x1,y1)-(x2,y2), like a coil spring.
function coilPoints(x1, y1, x2, y2) {
  const len = Math.hypot(x2 - x1, y2 - y1)
  const ux = (x2 - x1) / len
  const uy = (y2 - y1) / len
  const nx = -uy
  const ny = ux
  const segs = 12
  const amp = 11
  const lead = 0.12 * len
  const pts = [[x1, y1]]
  for (let i = 1; i < segs; i++) {
    const t = lead + ((len - 2 * lead) * i) / segs
    const s = i % 2 ? amp : -amp
    pts.push([x1 + ux * t + nx * s, y1 + uy * t + ny * s])
  }
  pts.push([x2, y2])
  return pts.map((p) => p.join(',')).join(' ')
}

const ink = { stroke: 'currentColor', strokeWidth: 2, fill: 'none' }
const label = { fontSize: 14, fill: 'currentColor', fontFamily: 'Georgia, serif' }

function Arrow({ x1, y1, x2, y2 }) {
  // Arrowhead at (x2, y2), pointing along the line from (x1, y1).
  const dx = x2 - x1
  const dy = y2 - y1
  const len = Math.hypot(dx, dy)
  const ux = dx / len
  const uy = dy / len
  const bx = x2 - ux * 9
  const by = y2 - uy * 9
  return (
    <g>
      <line x1={x1} y1={y1} x2={bx} y2={by} {...ink} />
      <polygon points={`${x2},${y2} ${bx - uy * 4},${by + ux * 4} ${bx + uy * 4},${by - ux * 4}`} fill="currentColor" />
    </g>
  )
}

export default function SpringMassDiagram({ orientation = 'vertical', kLabel = 'k', massLabel = 'm', axisLabel, showEquilibrium = false }) {
  if (orientation === 'horizontal') {
    return (
      <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Spring-mass system">
        <rect x="60" y="110" width="12" height="80" fill="currentColor" opacity="0.35" />
        <line x1="50" y1="175" x2="340" y2="175" {...ink} />
        <polyline points={coilPoints(72, 150, 240, 150)} {...ink} />
        <rect x="240" y="125" width="80" height="50" fill="#c9a77c" stroke="currentColor" strokeWidth="2" />
        <text x="280" y="155" textAnchor="middle" style={label}>{massLabel}</text>
        <text x="130" y="135" textAnchor="middle" style={label}>{kLabel}</text>
        <Arrow x1={260} y1={98} x2={380} y2={98} />
        {axisLabel ? <text x="392" y="103" style={label}>{axisLabel}</text> : null}
      </svg>
    )
  }
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Spring-mass system">
      <rect x="180" y="24" width="200" height="8" fill="currentColor" opacity="0.35" />
      <polyline points={coilPoints(280, 32, 280, 150)} {...ink} />
      <rect x="240" y="150" width="80" height="50" fill="#c9a77c" stroke="currentColor" strokeWidth="2" />
      <text x="280" y="180" textAnchor="middle" style={label}>{massLabel}</text>
      <text x="310" y="100" style={label}>{kLabel}</text>
      {showEquilibrium ? (
        <g>
          <line x1="150" y1="150" x2="410" y2="150" stroke="currentColor" strokeWidth="1" strokeDasharray="6 5" />
          <text x="150" y="143" style={label}>equilibrium</text>
        </g>
      ) : null}
      <Arrow x1={425} y1={150} x2={425} y2={235} />
      {axisLabel ? <text x="436" y="236" style={label}>{axisLabel}</text> : null}
    </svg>
  )
}
