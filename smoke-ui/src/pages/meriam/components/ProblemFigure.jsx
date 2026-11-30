// Simplified figures for the dynamics (gravitation) problems, drawn from the book figures.
// Same style as SpringMassDiagram: #1f2937 strokes, one 560x300 viewBox, short labels.
// Sizes and distances are not to scale unless stated.

const ink = { stroke: '#1f2937', strokeWidth: 2, fill: 'none' }
const dashed = { stroke: '#1f2937', strokeWidth: 1, strokeDasharray: '6 5', fill: 'none' }
const label = { fontSize: 14, fill: '#1f2937', fontFamily: 'Georgia, serif' }
const small = { fontSize: 12, fill: '#1f2937', fontFamily: 'Georgia, serif' }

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
      <polygon points={`${x2},${y2} ${bx - uy * 4},${by + ux * 4} ${bx + uy * 4},${by - ux * 4}`} fill="#1f2937" />
    </g>
  )
}

// Book 1/5: titanium sphere (radius R) and copper sphere (radius 2R), centres 6R apart at 35 deg to x.
function SpheresFigure() {
  const ang = (35 * Math.PI) / 180
  const T = { x: 150, y: 230, r: 25 }
  const d = 300
  const C = { x: T.x + d * Math.cos(ang), y: T.y - d * Math.sin(ang), r: 50 }
  const arcEnd = { x: T.x + 50 * Math.cos(ang), y: T.y - 50 * Math.sin(ang) }
  const mid = { x: (T.x + C.x) / 2, y: (T.y + C.y) / 2 }
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Titanium and copper spheres">
      <line x1={T.x} y1={T.y} x2={C.x} y2={C.y} {...dashed} />
      <line x1={T.x} y1={T.y} x2={T.x + 80} y2={T.y} {...dashed} />
      <path d={`M ${T.x + 50} ${T.y} A 50 50 0 0 0 ${arcEnd.x} ${arcEnd.y}`} {...ink} strokeWidth="1.5" />
      <text x={T.x + 60} y={T.y - 10} style={label}>35&#176;</text>
      <circle cx={T.x} cy={T.y} r={T.r} fill="#8b98a6" stroke="#1f2937" strokeWidth="2" />
      <circle cx={C.x} cy={C.y} r={C.r} fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <text x={T.x - 34} y={T.y + 5} textAnchor="end" style={label}>R</text>
      <text x={C.x - 58} y={C.y + 5} textAnchor="end" style={label}>2R</text>
      <text x={mid.x - 30} y={mid.y - 12} textAnchor="end" style={label}>6R</text>
      <text x={T.x} y={280} textAnchor="middle" style={label}>Titanium</text>
      <text x={C.x + 56} y={C.y + 5} style={label}>Copper</text>
      <Arrow x1={40} y1={285} x2={100} y2={285} />
      <text x={106} y={290} style={label}>x</text>
      <Arrow x1={40} y1={285} x2={40} y2={225} />
      <text x={46} y={222} style={label}>y</text>
    </svg>
  )
}

// Book 1/6, 1/7, 1/8: the earth, with an optional north-pole altitude, a latitude point or an orbit ring.
function EarthFigure({ latitude, showPole = false, altitudeLabel, orbitLabel }) {
  const cx = 220
  const cy = 160
  const r = 100
  const hasLat = latitude != null
  const lam = hasLat ? (latitude * Math.PI) / 180 : 0
  const P = { x: cx + r * Math.cos(lam), y: cy - r * Math.sin(lam) }
  const half = lam / 2
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Earth">
      {orbitLabel ? (
        <g>
          <circle cx={cx} cy={cy} r={r + 50} {...dashed} />
          <text x={cx + r + 56} y={cy - 6} style={small}>{orbitLabel}</text>
        </g>
      ) : null}
      <circle cx={cx} cy={cy} r={r} fill="#c9a77c" fillOpacity="0.35" stroke="#1f2937" strokeWidth="2" />
      {hasLat ? (
        <g>
          <line x1={cx - r - 20} y1={cy} x2={cx + r + 20} y2={cy} {...dashed} />
          <line x1={cx} y1={cy} x2={P.x} y2={P.y} {...ink} strokeWidth="1.5" />
          <path
            d={`M ${cx + 40} ${cy} A 40 40 0 0 0 ${cx + 40 * Math.cos(lam)} ${cy - 40 * Math.sin(lam)}`}
            {...ink}
            strokeWidth="1.5"
          />
          <circle cx={P.x} cy={P.y} r="4" fill="#1f2937" />
          <text x={cx + 56 * Math.cos(half)} y={cy - 56 * Math.sin(half) + 4} style={label}>{latitude}&#176;</text>
        </g>
      ) : null}
      {showPole ? (
        <g>
          <line x1={cx} y1={cy} x2={cx} y2={cy - r} {...ink} strokeWidth="1.5" />
          <text x={cx - 10} y={cy - r / 2} textAnchor="end" style={label}>R</text>
          <Arrow x1={cx} y1={cy - r} x2={cx} y2={cy - r - 38} />
          {altitudeLabel ? <text x={cx + 10} y={cy - r - 16} style={label}>{altitudeLabel}</text> : null}
        </g>
      ) : null}
    </svg>
  )
}

// Book 1/11: sun, earth and moon on the earth-sun line. Position A is on the far side of the earth from the sun,
// position B is on the sun side. Distances are not to scale.
function SunEarthMoonFigure({ position = 'A' }) {
  const sun = { x: 70, y: 150 }
  const earth = { x: 330, y: 150 }
  const orbit = 90
  const A = { x: earth.x + orbit, y: earth.y }
  const B = { x: earth.x - orbit, y: earth.y }
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Sun, earth and moon">
      <circle cx={sun.x} cy={sun.y} r="26" fill="#f2d27a" stroke="#1f2937" strokeWidth="2" />
      <text x={sun.x} y={sun.y + 48} textAnchor="middle" style={label}>Sun</text>
      <Arrow x1={108} y1={96} x2={168} y2={96} />
      <Arrow x1={108} y1={150} x2={168} y2={150} />
      <Arrow x1={108} y1={204} x2={168} y2={204} />
      <text x={108} y={80} style={label}>Sunlight</text>
      <circle cx={earth.x} cy={earth.y} r={orbit} {...dashed} />
      <circle cx={earth.x} cy={earth.y} r="34" fill="#c9a77c" fillOpacity="0.35" stroke="#1f2937" strokeWidth="2" />
      <text x={earth.x} y={earth.y + 52} textAnchor="middle" style={label}>Earth</text>
      <circle cx={A.x} cy={A.y} r="8" fill={position === 'A' ? '#1f2937' : 'none'} stroke="#1f2937" strokeWidth="2" />
      <circle cx={B.x} cy={B.y} r="8" fill={position === 'B' ? '#1f2937' : 'none'} stroke="#1f2937" strokeWidth="2" />
      <text x={A.x + 14} y={A.y - 10} style={label}>A</text>
      <text x={B.x - 14} y={B.y - 10} textAnchor="end" style={label}>B</text>
      <text x={earth.x} y={280} textAnchor="middle" style={small}>Moon on orbit; not to scale</text>
    </svg>
  )
}

// Book 1/10: particle on Jupiter's orbit about the sun, at angle theta from the sun-Jupiter line.
function JupiterFigure() {
  const sun = { x: 120, y: 150 }
  const R = 130
  const ang = (35 * Math.PI) / 180
  const jup = { x: sun.x + R, y: sun.y }
  const m = { x: sun.x + R * Math.cos(ang), y: sun.y - R * Math.sin(ang) }
  const arcEnd = { x: sun.x + 40 * Math.cos(ang), y: sun.y - 40 * Math.sin(ang) }
  const midAng = ang / 2
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Sun, Jupiter and particle">
      <circle cx={sun.x} cy={sun.y} r={R} {...dashed} />
      <line x1={sun.x} y1={sun.y} x2={jup.x} y2={jup.y} {...dashed} />
      <line x1={sun.x} y1={sun.y} x2={m.x} y2={m.y} {...ink} strokeWidth="1.5" />
      <line x1={m.x} y1={m.y} x2={jup.x} y2={jup.y} {...dashed} />
      <path d={`M ${sun.x + 40} ${sun.y} A 40 40 0 0 0 ${arcEnd.x} ${arcEnd.y}`} {...ink} strokeWidth="1.5" />
      <text x={sun.x + 58 * Math.cos(midAng)} y={sun.y - 58 * Math.sin(midAng) + 4} style={label}>&#952;</text>
      <circle cx={sun.x} cy={sun.y} r="22" fill="#f2d27a" stroke="#1f2937" strokeWidth="2" />
      <text x={sun.x} y={sun.y + 42} textAnchor="middle" style={label}>Sun</text>
      <circle cx={jup.x} cy={jup.y} r="14" fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <text x={jup.x} y={jup.y + 34} textAnchor="middle" style={label}>Jupiter</text>
      <circle cx={m.x} cy={m.y} r="6" fill="#1f2937" />
      <text x={m.x + 10} y={m.y - 8} style={label}>m</text>
      <text x={300} y={284} textAnchor="middle" style={small}>theta not to scale</text>
    </svg>
  )
}

// Book 2/9: ball 1 thrown up at v1, ball 2 thrown 3 s later from the same ground level; they meet at 300 ft.
// Heights and speeds are not to scale.
function BallsFigure() {
  const ground = 262
  const hy = ground - 150
  const x = 230
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Two balls thrown upward and meeting at 300 ft">
      <line x1={60} y1={ground} x2={500} y2={ground} {...ink} />
      <line x1={x} y1={ground} x2={x} y2={hy} {...dashed} />
      <line x1={x - 80} y1={hy} x2={x + 120} y2={hy} {...dashed} />
      <text x={x + 128} y={hy + 5} style={label}>300 ft</text>
      <Arrow x1={x - 40} y1={ground - 6} x2={x - 40} y2={ground - 70} />
      <text x={x - 50} y={ground - 40} textAnchor="end" style={label}>v1 = 160 ft/s</text>
      <Arrow x1={x + 40} y1={ground - 6} x2={x + 40} y2={ground - 56} />
      <text x={x + 50} y={ground - 30} style={label}>v2</text>
      <circle cx={x} cy={hy} r="8" fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <text x={x - 14} y={hy - 12} textAnchor="end" style={label}>collision</text>
      <text x={x} y={288} textAnchor="middle" style={small}>Ball 2 thrown 3 s after ball 1; not to scale</text>
    </svg>
  )
}

// Book 2/45: projectile fired straight up from A; B is 375 ft away on the same level, and the line of sight
// from B to the projectile is 30 deg above the horizontal. Not to scale.
function LineOfSightFigure() {
  const ground = 250
  const ang = (30 * Math.PI) / 180
  const A = { x: 110 }
  const B = { x: A.x + 187 }
  const hy = ground - 108
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Projectile fired up from A, line of sight from B">
      <line x1={60} y1={ground} x2={520} y2={ground} {...ink} />
      <line x1={A.x} y1={ground} x2={A.x} y2={60} {...dashed} />
      <line x1={B.x} y1={ground} x2={A.x} y2={hy} {...ink} strokeWidth="1.5" />
      <path
        d={`M ${B.x - 50} ${ground} A 50 50 0 0 0 ${B.x - 50 * Math.cos(ang)} ${ground - 50 * Math.sin(ang)}`}
        {...ink}
        strokeWidth="1.5"
      />
      <text x={B.x - 62} y={ground - 8} textAnchor="end" style={label}>30&#176;</text>
      <circle cx={A.x} cy={hy} r="5" fill="#1f2937" />
      <Arrow x1={A.x - 22} y1={190} x2={A.x - 22} y2={150} />
      <text x={A.x - 30} y={175} textAnchor="end" style={label}>v0 = 255 ft/s</text>
      <text x={A.x + 8} y={ground - 8} style={label}>A</text>
      <text x={B.x + 8} y={ground - 8} style={label}>B</text>
      <Arrow x1={A.x} y1={ground + 18} x2={B.x} y2={ground + 18} />
      <Arrow x1={B.x} y1={ground + 18} x2={A.x} y2={ground + 18} />
      <text x={(A.x + B.x) / 2} y={ground + 38} textAnchor="middle" style={label}>375 ft</text>
    </svg>
  )
}

// Book 2/50: pin P slides in a horizontal slot (guide A) and a vertical slot (guide B) at right angles.
function SlotsFigure() {
  const O = { x: 90, y: 275 }
  const P = { x: 270, y: 150 }
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Pin P in two right-angle slots">
      <rect x={120} y={P.y - 7} width={320} height={14} fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <rect x={P.x - 7} y={80} width={14} height={170} fill="#8b98a6" stroke="#1f2937" strokeWidth="2" />
      <text x={108} y={P.y + 5} textAnchor="end" style={label}>A</text>
      <text x={P.x} y={70} textAnchor="middle" style={label}>B</text>
      <circle cx={P.x} cy={P.y} r="7" fill="#1f2937" />
      <text x={P.x + 12} y={P.y - 10} style={label}>P</text>
      <Arrow x1={O.x} y1={O.y} x2={470} y2={O.y} />
      <text x={478} y={O.y + 5} style={label}>x</text>
      <Arrow x1={O.x} y1={O.y} x2={O.x} y2={40} />
      <text x={O.x + 8} y={38} style={label}>y</text>
      <text x={O.x} y={293} textAnchor="middle" style={small}>Slots at right angles; not to scale</text>
    </svg>
  )
}

// Book 2/102: sinusoidal slalom path, cones L apart on the centre line, path swings 3 m either side of it.
// Vertical scale exaggerated; not to scale.
function SlalomFigure() {
  const x0 = 80
  const span = 420
  const mid = 150
  const amp = 50
  const pts = []
  for (let i = 0; i <= 80; i += 1) {
    const t = i / 80
    pts.push(`${(x0 + t * span).toFixed(1)},${(mid - amp * Math.sin(4 * Math.PI * t)).toFixed(1)}`)
  }
  const cones = [0, 1, 2, 3, 4].map((k) => x0 + (k * span) / 4)
  const peakX = x0 + span / 8
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Sinusoidal slalom course with cones">
      <line x1={60} y1={mid} x2={520} y2={mid} {...dashed} />
      <polyline points={pts.join(' ')} {...ink} strokeWidth="2" />
      {cones.map((cx) => (
        <circle key={cx} cx={cx} cy={mid} r="5" fill="#f2d27a" stroke="#1f2937" strokeWidth="2" />
      ))}
      <Arrow x1={cones[0]} y1={225} x2={cones[1]} y2={225} />
      <Arrow x1={cones[1]} y1={225} x2={cones[0]} y2={225} />
      <text x={(cones[0] + cones[1]) / 2} y={246} textAnchor="middle" style={label}>L</text>
      <Arrow x1={peakX} y1={mid} x2={peakX} y2={mid - amp} />
      <text x={peakX + 10} y={mid - amp / 2 + 4} style={label}>3 m</text>
      <Arrow x1={80} y1={60} x2={150} y2={60} />
      <text x={115} y={48} textAnchor="middle" style={label}>v</text>
      <text x={280} y={290} textAnchor="middle" style={small}>Path offsets not to scale</text>
    </svg>
  )
}

// Book 3/1: crate sliding along a floor with speed v0 at x = 0. Not to scale.
function CrateFloorFigure() {
  const floorY = 210
  const x0 = 200
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Crate sliding along a floor with initial speed">
      <line x1={60} y1={floorY} x2={520} y2={floorY} {...ink} />
      <rect x={x0} y={floorY - 56} width={84} height={56} fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <text x={x0 + 42} y={floorY - 24} textAnchor="middle" style={label}>50 kg</text>
      <Arrow x1={x0 + 96} y1={floorY - 28} x2={x0 + 210} y2={floorY - 28} />
      <text x={x0 + 150} y={floorY - 38} textAnchor="middle" style={label}>v0 = 6 m/s</text>
      <Arrow x1={x0} y1={floorY + 30} x2={x0 + 110} y2={floorY + 30} />
      <text x={x0 + 120} y={floorY + 35} style={label}>x</text>
      <text x={x0} y={floorY + 52} style={small}>x = 0 at start</text>
      <text x={60} y={60} style={label}>&#956;k = 0.40</text>
      <text x={280} y={290} textAnchor="middle" style={small}>Not to scale</text>
    </svg>
  )
}

// Book 3/2: crate on a 15 deg incline, pulled up the slope by P parallel to the incline. Not to scale.
function CrateInclineFigure() {
  const th = (15 * Math.PI) / 180
  const base = { x: 60, y: 250 }
  const L = 440
  const top = { x: base.x + L, y: base.y - L * Math.tan(th) }
  const p = { x: base.x + 0.45 * L, y: base.y - 0.45 * L * Math.tan(th) }
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Crate on a 15 degree incline pulled up by force P">
      <polygon points={`${base.x},${base.y} ${top.x},${base.y} ${top.x},${top.y}`} fill="#8b98a6" stroke="#1f2937" strokeWidth="2" />
      <path d={`M ${base.x + 40} ${base.y} A 40 40 0 0 0 ${base.x + 40 * Math.cos(th)} ${base.y - 40 * Math.sin(th)}`} {...ink} strokeWidth="1.5" />
      <text x={base.x + 52} y={base.y - 26} style={label}>15&#176;</text>
      <g transform={`translate(${p.x} ${p.y}) rotate(-15)`}>
        <rect x={-40} y={-50} width={80} height={50} fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
        <text x={0} y={-20} textAnchor="middle" style={label}>50 kg</text>
        <Arrow x1={44} y1={-25} x2={130} y2={-25} />
        <text x={96} y={-34} textAnchor="middle" style={label}>P</text>
      </g>
      <text x={60} y={60} style={label}>&#956;s = 0.20</text>
      <text x={60} y={82} style={label}>&#956;k = 0.15</text>
      <text x={280} y={290} textAnchor="middle" style={small}>Not to scale</text>
    </svg>
  )
}

// Book 3/15: cart on a 20 deg incline, pulled by a cable at 15 deg to the slope, from a worker. Not to scale.
function CartInclineFigure() {
  const th = (20 * Math.PI) / 180
  const c = Math.cos(th)
  const s = Math.sin(th)
  const base = { x: 60, y: 250 }
  const L = 440
  const top = { x: base.x + L, y: base.y - L * Math.tan(th) }
  const p = { x: base.x + 0.5 * L, y: base.y - 0.5 * L * Math.tan(th) }
  // Cable attaches at the cart's right side, cart-local (30, -20), after the rotation of -20 deg.
  const ap = { x: p.x + 30 * c - 20 * s, y: p.y - 30 * s - 20 * c }
  const phi = ((20 + 15) * Math.PI) / 180
  const end = { x: ap.x + 170 * Math.cos(phi), y: ap.y - 170 * Math.sin(phi) }
  const mid = { x: (ap.x + end.x) / 2, y: (ap.y + end.y) / 2 }
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Cart on a 20 degree incline pulled by a cable">
      <polygon points={`${base.x},${base.y} ${top.x},${base.y} ${top.x},${top.y}`} fill="#8b98a6" stroke="#1f2937" strokeWidth="2" />
      <path d={`M ${base.x + 40} ${base.y} A 40 40 0 0 0 ${base.x + 40 * c} ${base.y - 40 * s}`} {...ink} strokeWidth="1.5" />
      <text x={base.x + 50} y={base.y - 26} style={label}>20&#176;</text>
      <g transform={`translate(${p.x} ${p.y}) rotate(-20)`}>
        <rect x={-30} y={-40} width={60} height={40} fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
        <text x={0} y={-16} textAnchor="middle" style={label}>50 kg</text>
      </g>
      <line x1={ap.x} y1={ap.y} x2={end.x} y2={end.y} {...ink} strokeWidth="1.5" />
      <path
        d={`M ${ap.x + 36 * c} ${ap.y - 36 * s} A 36 36 0 0 0 ${ap.x + 36 * Math.cos(phi)} ${ap.y - 36 * Math.sin(phi)}`}
        {...ink}
        strokeWidth="1.5"
      />
      <text x={ap.x + 44} y={ap.y - 14} style={label}>15&#176;</text>
      <text x={mid.x} y={mid.y - 10} textAnchor="middle" style={label}>T</text>
      <circle cx={end.x} cy={end.y} r="5" fill="#1f2937" />
      <text x={end.x} y={end.y - 12} textAnchor="middle" style={small}>worker</text>
      <text x={280} y={290} textAnchor="middle" style={small}>Not to scale</text>
    </svg>
  )
}

// Book 4/13: escalator at 30 deg, 20 ft rise, 10 standing passengers and 3 boys running down. Not to scale.
function EscalatorFigure() {
  const th = (30 * Math.PI) / 180
  const c = Math.cos(th)
  const s = Math.sin(th)
  const base = { x: 80, y: 250 }
  const L = 420
  const top = { x: base.x + L * c, y: base.y - L * s }
  const mid = { x: (base.x + top.x) / 2, y: (base.y + top.y) / 2 }
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Escalator at 30 degrees rising 20 feet">
      <line x1={base.x} y1={base.y} x2={top.x} y2={top.y} {...ink} strokeWidth="3" />
      <line x1={base.x} y1={base.y} x2={top.x} y2={base.y} {...dashed} />
      <line x1={top.x} y1={base.y} x2={top.x} y2={top.y} {...dashed} />
      <text x={top.x + 10} y={(base.y + top.y) / 2} style={label}>20 ft</text>
      <path d={`M ${base.x + 50} ${base.y} A 50 50 0 0 0 ${base.x + 50 * c} ${base.y - 50 * s}`} {...ink} strokeWidth="1.5" />
      <text x={base.x + 62} y={base.y - 14} style={label}>30&#176;</text>
      <Arrow x1={mid.x - 40 * c} y1={mid.y + 40 * s} x2={mid.x + 40 * c} y2={mid.y - 40 * s} />
      <text x={mid.x - 30} y={mid.y + 36} style={label}>1 ft/s</text>
      <g transform={`translate(${base.x + 0.25 * L * c} ${base.y - 0.25 * L * s}) rotate(-30)`}>
        <rect x={-10} y={-44} width={20} height={44} fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      </g>
      <g transform={`translate(${base.x + 0.4 * L * c} ${base.y - 0.4 * L * s}) rotate(-30)`}>
        <rect x={-10} y={-44} width={20} height={44} fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      </g>
      <g transform={`translate(${base.x + 0.7 * L * c} ${base.y - 0.7 * L * s}) rotate(-30)`}>
        <rect x={-10} y={-34} width={20} height={34} fill="#8b98a6" stroke="#1f2937" strokeWidth="2" />
        <text x={0} y={-42} textAnchor="middle" style={small}>boys</text>
      </g>
      <text x={base.x + 0.4 * L * c + 14} y={base.y - 0.4 * L * s + 4} style={small}>10 people</text>
      <text x={60} y={60} style={label}>Boys: 2 ft/s down, relative</text>
      <text x={280} y={290} textAnchor="middle" style={small}>Not to scale</text>
    </svg>
  )
}

// Book 4/17: 300 kg and 400 kg mine cars on a horizontal track, coupled on impact; 100 kg boulder drops into the 300 kg car. Not to scale.
function MineCarsFigure() {
  const track = 250
  const th = (30 * Math.PI) / 180
  const A = { x: 170, w: 110 }
  const B = { x: 370, w: 110 }
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Two mine cars on a track with a boulder falling into the first car">
      <line x1={40} y1={track} x2={530} y2={track} {...ink} strokeWidth="3" />
      <rect x={A.x} y={track - 40} width={A.w} height={40} fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <circle cx={A.x + 22} cy={track} r="7" fill="#1f2937" />
      <circle cx={A.x + A.w - 22} cy={track} r="7" fill="#1f2937" />
      <text x={A.x + A.w / 2} y={track - 16} textAnchor="middle" style={label}>300 kg</text>
      <Arrow x1={A.x - 10} y1={track + 28} x2={A.x + 70} y2={track + 28} />
      <text x={A.x + 30} y={track + 48} style={label}>0.6 m/s</text>
      <rect x={B.x} y={track - 40} width={B.w} height={40} fill="#8b98a6" stroke="#1f2937" strokeWidth="2" />
      <circle cx={B.x + 22} cy={track} r="7" fill="#1f2937" />
      <circle cx={B.x + B.w - 22} cy={track} r="7" fill="#1f2937" />
      <text x={B.x + B.w / 2} y={track - 16} textAnchor="middle" style={label}>400 kg</text>
      <Arrow x1={B.x + B.w + 10} y1={track + 28} x2={B.x + B.w - 60} y2={track + 28} />
      <text x={B.x + 40} y={track + 48} style={label}>0.3 m/s</text>
      <g transform={`translate(${A.x + 40} ${track - 130})`}>
        <circle cx={0} cy={0} r="12" fill="#1f2937" />
        <text x={0} y={-20} textAnchor="middle" style={small}>100 kg</text>
      </g>
      <line x1={A.x + 40} y1={track - 130} x2={A.x + 80} y2={track - 130 + 80 * Math.tan(th)} {...dashed} />
      <Arrow x1={A.x + 40} y1={track - 130} x2={A.x + 40 + 100 * Math.cos(th)} y2={track - 130 + 100 * Math.sin(th)} />
      <text x={A.x + 40 + 100 * Math.cos(th) + 6} y={track - 130 + 100 * Math.sin(th) + 4} style={label}>1.2 m/s</text>
      <text x={A.x + 62} y={track - 120} style={label}>30&#176;</text>
      <text x={280} y={290} textAnchor="middle" style={small}>Not to scale</text>
    </svg>
  )
}

// Book 5/5: magnetic tape fed over a small pulley (radius r, point A) and a larger pulley (radius 4 in, point B). Not to scale.
function TapePulleysFigure() {
  const a = { x: 170, y: 170, r: 40 }
  const b = { x: 400, y: 170, r: 70 }
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Tape over a small pulley A and a larger pulley B">
      <circle cx={a.x} cy={a.y} r={a.r} {...ink} />
      <circle cx={b.x} cy={b.y} r={b.r} {...ink} />
      <line x1={a.x} y1={a.y - a.r} x2={b.x} y2={b.y - b.r} {...ink} strokeWidth="3" />
      <line x1={a.x} y1={a.y + a.r} x2={b.x} y2={b.y + b.r} {...ink} strokeWidth="3" />
      <circle cx={a.x} cy={a.y - a.r} r="5" fill="#1f2937" />
      <text x={a.x - 12} y={a.y - a.r - 10} textAnchor="end" style={label}>A</text>
      <circle cx={b.x + b.r * Math.cos(-Math.PI / 4)} cy={b.y + b.r * Math.sin(-Math.PI / 4)} r="5" fill="#1f2937" />
      <text x={b.x + 60} y={b.y + 52} style={label}>B</text>
      <line x1={a.x} y1={a.y} x2={a.x - a.r} y2={a.y} {...dashed} />
      <text x={a.x - a.r / 2} y={a.y + 18} textAnchor="middle" style={label}>r</text>
      <line x1={b.x} y1={b.y} x2={b.x + b.r} y2={b.y} {...dashed} />
      <text x={b.x + b.r / 2} y={b.y - 8} textAnchor="middle" style={label}>4 in</text>
      <Arrow x1={230} y1={122} x2={300} y2={113} />
      <text x={265} y={100} textAnchor="middle" style={label}>v</text>
      <text x={280} y={290} textAnchor="middle" style={small}>Not to scale</text>
    </svg>
  )
}

// Book 6/1: 30 kg bar OB hinged at O on an accelerating frame, held by a roller at A. Not to scale.
function BarOnRollerFigure() {
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Vertical bar hinged at O on an accelerating frame, supported by a roller at A">
      <rect x={120} y={120} width={80} height={130} fill="#8b98a6" stroke="#1f2937" strokeWidth="2" />
      <rect x={120} y={230} width={170} height={20} fill="#8b98a6" stroke="#1f2937" strokeWidth="2" />
      <line x1={230} y1={230} x2={230} y2={60} stroke="#c9a77c" strokeWidth="6" />
      <line x1={230} y1={230} x2={230} y2={60} {...ink} strokeWidth="1" />
      <circle cx={218} cy={170} r="10" fill="#fff" stroke="#1f2937" strokeWidth="2" />
      <text x={200} y={160} textAnchor="end" style={label}>A</text>
      <text x={244} y={62} style={label}>B</text>
      <circle cx={230} cy={230} r="4" fill="#1f2937" />
      <text x={244} y={258} style={label}>O</text>
      <line x1={270} y1={60} x2={270} y2={230} {...dashed} />
      <text x={280} y={130} style={small}>3000 mm</text>
      <text x={280} y={205} style={small}>1000 mm</text>
      <Arrow x1={320} y1={240} x2={420} y2={240} />
      <text x={370} y={262} textAnchor="middle" style={label}>a = 20 m/s&#178;</text>
      <text x={280} y={290} textAnchor="middle" style={small}>Not to scale</text>
    </svg>
  )
}

// Book 6/2: right-angle bar (equal 8 in legs, hinged at C) on a plate accelerating to the right, resting on pegs A and B. Not to scale.
function RightAngleBarFigure() {
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Right-angle bar hinged at C on an accelerating plate, resting on pegs A and B">
      <rect x={110} y={100} width={220} height={180} fill="#8b98a6" stroke="#1f2937" strokeWidth="2" />
      <line x1={200} y1={150} x2={285} y2={150} stroke="#c9a77c" strokeWidth="8" />
      <line x1={200} y1={150} x2={200} y2={260} stroke="#c9a77c" strokeWidth="8" />
      <circle cx={285} cy={150} r="5" fill="#1f2937" />
      <text x={292} y={142} style={label}>C</text>
      <circle cx={165} cy={268} r="8" fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <circle cx={225} cy={268} r="8" fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <text x={165} y={292} textAnchor="middle" style={label}>A</text>
      <text x={225} y={292} textAnchor="middle" style={label}>B</text>
      <line x1={200} y1={128} x2={285} y2={128} {...dashed} />
      <text x={242} y={120} textAnchor="middle" style={small}>8 in</text>
      <line x1={150} y1={150} x2={150} y2={260} {...dashed} />
      <text x={138} y={208} textAnchor="end" style={small}>8 in</text>
      <Arrow x1={360} y1={190} x2={450} y2={190} />
      <text x={405} y={178} textAnchor="middle" style={label}>a</text>
      <text x={280} y={20} textAnchor="middle" style={small}>Bar weighs 6 lb</text>
    </svg>
  )
}

// Book 7/69: 6 kg disk on a vertical shaft, 0.05 mm off centre, bearings A and B below it. Not to scale.
function DiskImbalanceFigure() {
  return (
    <svg viewBox="0 0 560 300" width="100%" role="img" aria-label="Disk on a vertical shaft with bearings A and B below it">
      <ellipse cx={300} cy={60} rx={100} ry={22} fill="#8b98a6" stroke="#1f2937" strokeWidth="2" />
      <circle cx={300} cy={60} r="4" fill="#1f2937" />
      <circle cx={345} cy={60} r="5" fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <text x={345} y={44} textAnchor="middle" style={small}>m</text>
      <line x1={300} y1={60} x2={345} y2={60} {...dashed} />
      <text x={330} y={76} style={small}>0.05 mm</text>
      <line x1={300} y1={82} x2={300} y2={250} stroke="#c9a77c" strokeWidth="6" />
      <rect x={260} y={130} width={80} height={22} fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <text x={230} y={146} textAnchor="end" style={label}>A</text>
      <rect x={260} y={230} width={80} height={22} fill="#c9a77c" stroke="#1f2937" strokeWidth="2" />
      <text x={230} y={246} textAnchor="end" style={label}>B</text>
      <Arrow x1={420} y1={60} x2={420} y2={130} />
      <text x={432} y={100} style={label}>150 mm</text>
      <Arrow x1={420} y1={130} x2={420} y2={230} />
      <text x={432} y={185} style={label}>200 mm</text>
      <text x={280} y={290} textAnchor="middle" style={small}>Not to scale</text>
    </svg>
  )
}

export default function ProblemFigure({ figure, ...props }) {
  if (figure === 'spheres') return <SpheresFigure />
  if (figure === 'earth') return <EarthFigure {...props} />
  if (figure === 'sunEarthMoon') return <SunEarthMoonFigure {...props} />
  if (figure === 'jupiter') return <JupiterFigure />
  if (figure === 'projectileBalls') return <BallsFigure />
  if (figure === 'lineOfSight') return <LineOfSightFigure />
  if (figure === 'slots') return <SlotsFigure />
  if (figure === 'slalom') return <SlalomFigure />
  if (figure === 'crateFloor') return <CrateFloorFigure />
  if (figure === 'crateIncline') return <CrateInclineFigure />
  if (figure === 'cartIncline') return <CartInclineFigure />
  if (figure === 'escalator') return <EscalatorFigure />
  if (figure === 'mineCars') return <MineCarsFigure />
  if (figure === 'tapePulleys') return <TapePulleysFigure />
  if (figure === 'barOnRoller') return <BarOnRollerFigure />
  if (figure === 'rightAngleBar') return <RightAngleBarFigure />
  if (figure === 'diskImbalance') return <DiskImbalanceFigure />
  return null
}
