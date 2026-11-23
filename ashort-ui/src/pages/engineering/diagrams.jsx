import { useEffect, useMemo, useRef, useState } from 'react'
import { Pause, Play } from 'lucide-react'
import { fmt } from './common.jsx'
import Plot from './plot.jsx'
import { fourBar } from './calc/mechanisms.js'

// Diagrams for the engineering tools. Each one is drawn from the same inputs as
// its calculation, so the picture and the numbers always agree.

const W = 640
const H = 150
const X0 = 60
const X1 = 580
const Y = 60
const round3 = (v) => Math.round(v * 1000) / 1000

// Arrow from (x1, y1) to (x2, y2) with a filled head at (x2, y2).
function Arrow({ x1, y1, x2, y2, cls }) {
  const ang = Math.atan2(y2 - y1, x2 - x1)
  const bx = x2 - 9 * Math.cos(ang)
  const by = y2 - 9 * Math.sin(ang)
  const nx = -Math.sin(ang) * 4.5
  const ny = Math.cos(ang) * 4.5
  return (
    <g className={cls}>
      <line x1={x1} y1={y1} x2={bx} y2={by} />
      <polygon points={`${x2},${y2} ${bx + nx},${by + ny} ${bx - nx},${by - ny}`} />
    </g>
  )
}

// Bending moment at x. Sagging is positive; cantilever moments are hogging, so negative.
function momentAt(kase, x, L, a, P, w) {
  if (kase === 'ssPoint') {
    const RA = (P * (L - a)) / L
    return x <= a ? RA * x : RA * x - P * (x - a)
  }
  if (kase === 'ssUniform') return (w * x * (L - x)) / 2
  if (kase === 'cantEnd') return -P * (L - x)
  return (-w * (L - x) * (L - x)) / 2
}

// Support reactions in N, positive upward.
function reactionsFor(kase, L, a, P, w) {
  if (kase === 'ssPoint') return [(P * (L - a)) / L, (P * a) / L]
  if (kase === 'ssUniform') return [(w * L) / 2, (w * L) / 2]
  if (kase === 'cantEnd') return [P]
  return [w * L]
}

// Beam schematic with supports, loads, reactions and the bending moment diagram.
// For a point load on a simply supported beam, drag the load to change a.
export function BeamDiagram({ kase, L, a, P, w, onMoveLoad }) {
  const svgRef = useRef(null)
  const dragging = useRef(false)
  const cantilever = kase === 'cantEnd' || kase === 'cantUniform'
  const pointLoad = kase === 'ssPoint' || kase === 'cantEnd'
  const draggable = kase === 'ssPoint' && Boolean(onMoveLoad)
  const sx = (x) => X0 + (x / L) * (X1 - X0)
  const xFromEvent = (ev) => {
    const rect = svgRef.current.getBoundingClientRect()
    const px = ((ev.clientX - rect.left) / rect.width) * W
    return Math.min(L, Math.max(0, ((px - X0) / (X1 - X0)) * L))
  }

  const [R1, R2] = reactionsFor(kase, L, a, P, w)
  const reactions = cantilever ? [[X0, 'R', R1]] : [[X0, 'RA', R1], [X1, 'RB', R2]]
  const xs = Array.from({ length: 101 }, (_, i) => (L * i) / 100)
  const ys = xs.map((x) => momentAt(kase, x, L, a, P, w))
  const nU = 9
  const loadX = kase === 'ssPoint' ? sx(a) : X1

  return (
    <div>
      <svg
        ref={svgRef}
        className="eng-plot eng-schematic"
        viewBox={`0 0 ${W} ${H}`}
        role="img"
        aria-label="Beam with supports and loads"
        onPointerMove={(ev) => {
          if (dragging.current) onMoveLoad(round3(xFromEvent(ev)))
        }}
        onPointerUp={() => {
          dragging.current = false
        }}
        onPointerCancel={() => {
          dragging.current = false
        }}
      >
        {cantilever && <rect x={X0 - 10} y={Y - 30} width={10} height={60} className="eng-wall" />}
        <rect x={X0} y={Y - 5} width={X1 - X0} height={10} className="eng-beam" />

        {reactions.map(([x, label, val]) => {
          const left = x === X0
          return (
            <g key={label}>
              {!cantilever && <circle cx={x} cy={Y + 5} r={3.5} className="eng-pin" />}
              <Arrow x1={x} y1={Y + 36} x2={x} y2={Y + 8} cls="eng-reaction" />
              <text x={left ? x + 8 : x - 8} y={Y + 30} textAnchor={left ? 'start' : 'end'} className="eng-label">
                {label} = {fmt(val)} N
              </text>
            </g>
          )
        })}

        {pointLoad ? (
          <g
            className={draggable ? 'eng-drag' : undefined}
            onPointerDown={
              draggable
                ? (ev) => {
                    dragging.current = true
                    svgRef.current.setPointerCapture(ev.pointerId)
                  }
                : undefined
            }
          >
            <line x1={loadX} y1={Y - 42} x2={loadX} y2={Y - 7} className="eng-hit" />
            <Arrow x1={loadX} y1={Y - 42} x2={loadX} y2={Y - 7} cls="eng-load" />
            <text x={loadX + 8} y={Y - 36} className="eng-label">
              P = {fmt(P)} N
            </text>
          </g>
        ) : (
          <g>
            <line x1={X0} y1={Y - 36} x2={X1} y2={Y - 36} className="eng-load-line" />
            {Array.from({ length: nU }, (_, i) => {
              const x = X0 + (i * (X1 - X0)) / (nU - 1)
              return <Arrow key={i} x1={x} y1={Y - 36} x2={x} y2={Y - 7} cls="eng-load" />
            })}
            <text x={(X0 + X1) / 2} y={Y - 42} textAnchor="middle" className="eng-label">
              w = {fmt(w)} N/m
            </text>
          </g>
        )}

        <line x1={X0} y1={H - 22} x2={X1} y2={H - 22} className="eng-dim" />
        <line x1={X0} y1={H - 28} x2={X0} y2={H - 16} className="eng-dim" />
        <line x1={X1} y1={H - 28} x2={X1} y2={H - 16} className="eng-dim" />
        <text x={(X0 + X1) / 2} y={H - 6} textAnchor="middle" className="eng-label">
          L = {fmt(L)} m
        </text>
      </svg>
      {draggable && <p className="text-secondary eng-note">Drag the load along the beam to move it.</p>}
      <Plot xs={xs} ys={ys} xLabel="x (m)" yLabel="Bending moment (N·m), sagging positive" />
    </div>
  )
}

// Playback clock for an animated diagram. Advances the simulated time t from 0 to T at
// `rate` simulated seconds per real second, and restarts when resetKeys change. It starts
// paused if the system asks for reduced motion.
function usePlayback(T, rate, resetKeys) {
  const [t, setT] = useState(0)
  const [playing, setPlaying] = useState(false)

  useEffect(() => {
    setT(0)
    setPlaying(!window.matchMedia('(prefers-reduced-motion: reduce)').matches)
  }, resetKeys)

  useEffect(() => {
    if (!playing) return undefined
    let frame
    let last = performance.now()
    const step = (now) => {
      const dt = ((now - last) / 1000) * rate
      last = now
      setT((cur) => Math.min(T, cur + dt))
      frame = requestAnimationFrame(step)
    }
    frame = requestAnimationFrame(step)
    return () => cancelAnimationFrame(frame)
  }, [playing, T, rate])

  useEffect(() => {
    if (t >= T) setPlaying(false)
  }, [t, T])

  const toggle = () => {
    if (playing) {
      setPlaying(false)
      return
    }
    if (t >= T) setT(0)
    setPlaying(true)
  }
  const scrub = (value) => {
    setPlaying(false)
    setT(value)
  }
  return { t, playing, toggle, scrub }
}

// Play/pause button and time slider shared by the animated diagrams.
function Playback({ playing, onToggle, T, t, onScrub }) {
  return (
    <div className="eng-controls">
      <button type="button" className="btn btn-ghost btn-icon" onClick={onToggle} aria-label={playing ? 'Pause' : 'Play'}>
        {playing ? <Pause size={16} /> : <Play size={16} />}
      </button>
      <input
        type="range"
        className="eng-scrub"
        min={0}
        max={T}
        step={T / 1000}
        value={t}
        aria-label="Time"
        onChange={(e) => onScrub(Number(e.target.value))}
      />
    </div>
  )
}

// Angle that turns at `rate` rad/s while playing. It starts at startRad and stays there while paused,
// so the diagram shows the input angle until the user presses play.
function useSpin(rate, startRad) {
  const [phase, setPhase] = useState(startRad)
  const [playing, setPlaying] = useState(false)

  useEffect(() => {
    if (!playing) return undefined
    let frame
    let last = performance.now()
    const step = (now) => {
      const dt = (now - last) / 1000
      last = now
      setPhase((cur) => cur + dt * rate)
      frame = requestAnimationFrame(step)
    }
    frame = requestAnimationFrame(step)
    return () => cancelAnimationFrame(frame)
  }, [playing, rate])

  const toggle = () => {
    if (!playing) setPhase(startRad)
    setPlaying(!playing)
  }
  return { angle: playing ? phase : startRad, playing, toggle }
}

const degOf = (rad) => ((((rad * 180) / Math.PI) % 360) + 360) % 360

// Play/pause button for the mechanisms that turn from their input angle.
function SpinControl({ playing, onToggle }) {
  return (
    <div className="eng-controls">
      <button type="button" className="btn btn-ghost btn-icon" onClick={onToggle} aria-label={playing ? 'Pause' : 'Play'}>
        {playing ? <Pause size={16} /> : <Play size={16} />}
      </button>
      <span className="text-secondary eng-label">{playing ? 'Animating' : 'Press play to animate'}</span>
    </div>
  )
}

const PW = 640
const PH = 220
const GROUND = PH - 30

// Projectile flight from ground level. Plays in real time, can be paused and scrubbed.
// Starts playing when the inputs change, or stays still if the system asks for reduced motion.
export function ProjectileDiagram({ v0, angleDeg, g, range, maxHeight, flightTime, vx, vy }) {
  const T = flightTime
  const { t, playing, toggle, scrub } = usePlayback(T, 1, [v0, angleDeg, g])
  const s = Math.min((PW - 80) / range, (PH - 60) / maxHeight)
  const X = (x) => 40 + x * s
  const Y = (y) => GROUND - y * s
  const pos = (tt) => ({ x: vx * tt, y: vy * tt - (g * tt * tt) / 2 })

  const N = 60
  const trajectory = Array.from({ length: N + 1 }, (_, i) => {
    const q = pos((T * i) / N)
    return `${i === 0 ? 'M' : 'L'}${X(q.x).toFixed(1)} ${Y(q.y).toFixed(1)}`
  }).join(' ')
  const travelled = Array.from({ length: N + 1 }, (_, i) => {
    const q = pos((t * i) / N)
    return `${i === 0 ? 'M' : 'L'}${X(q.x).toFixed(1)} ${Y(q.y).toFixed(1)}`
  }).join(' ')
  const apexX = X(vx * (vy / g))
  const p = pos(t)

  return (
    <div>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${PW} ${PH}`} role="img" aria-label="Projectile path">
        <path d={trajectory} className="eng-path" />
        <path d={travelled} className="eng-curve" />
        <line x1={40} y1={GROUND} x2={PW - 40} y2={GROUND} className="eng-ground" />
        <line x1={apexX} y1={GROUND} x2={apexX} y2={Y(maxHeight)} className="eng-axis" />
        <text x={apexX + 6} y={Y(maxHeight) - 4} className="eng-label">
          H = {fmt(maxHeight)} m
        </text>
        <text x={X(range)} y={GROUND + 18} textAnchor="middle" className="eng-label">
          R = {fmt(range)} m
        </text>
        <circle cx={X(p.x)} cy={Y(p.y)} r={6} className="eng-ball" />
      </svg>
      <Playback playing={playing} onToggle={toggle} T={T} t={t} onScrub={scrub} />
      <p className="eng-readout">
        t = {fmt(t)} s · x = {fmt(p.x)} m · y = {fmt(Math.max(0, p.y))} m
      </p>
    </div>
  )
}

// Plane wall: hot face on the left, cold face on the right, the temperature profile
// through the slab, and an arrow for the direction of heat flow.
export function PlaneWallDiagram({ L, T1, T2, q }) {
  const x0 = 190
  const x1 = 450
  const yHi = 50
  const yLo = 110
  const tHi = Math.max(T1, T2)
  const tLo = Math.min(T1, T2)
  const yOf = (T) => (tHi > tLo ? yLo - ((T - tLo) / (tHi - tLo)) * (yLo - yHi) : (yHi + yLo) / 2)
  const fy = yLo + 26
  const flowRight = q >= 0

  return (
    <div>
      <p className="text-secondary eng-note">Heat flows from the hot face to the cold face.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Plane wall with temperature profile">
        <rect x={x0} y={yHi} width={x1 - x0} height={yLo - yHi} className="eng-slab" />
        <line x1={x0} y1={yOf(T1)} x2={x1} y2={yOf(T2)} className="eng-profile" />
        <circle cx={x0} cy={yOf(T1)} r={4} className="eng-ball" />
        <circle cx={x1} cy={yOf(T2)} r={4} className="eng-ball" />
        <text x={x0 - 10} y={yOf(T1) + 4} textAnchor="end" className="eng-label">T1 = {fmt(T1)}</text>
        <text x={x1 + 10} y={yOf(T2) + 4} textAnchor="start" className="eng-label">T2 = {fmt(T2)}</text>
        <line x1={x0} y1={yHi - 12} x2={x1} y2={yHi - 12} className="eng-dim" />
        <text x={(x0 + x1) / 2} y={yHi - 18} textAnchor="middle" className="eng-label">L = {fmt(L)} m</text>
        <Arrow x1={flowRight ? x0 + 10 : x1 - 10} y1={fy} x2={flowRight ? x1 - 10 : x0 + 10} y2={fy} cls="eng-flow" />
        <text x={(x0 + x1) / 2} y={fy + 18} textAnchor="middle" className="eng-label">q = {fmt(Math.abs(q))} W</text>
      </svg>
    </div>
  )
}

// Two streams separated by a wall. Counterflow sends the cold stream the other way.
export function ExchangerDiagram({ arrangement, ThIn, TcIn, Q, eps }) {
  const xa = 150
  const xb = 470
  const yHot = 52
  const yCold = 108
  const counter = arrangement === 'counterflow'
  const hotRight = true
  const coldRight = !counter

  return (
    <div>
      <p className="text-secondary eng-note">
        {counter ? 'Counterflow: the streams run in opposite directions.' : 'Parallel flow: both streams run the same way.'}
      </p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Heat exchanger streams">
        <rect x={xa} y={yHot + 10} width={xb - xa} height={yCold - yHot - 20} className="eng-slab" />
        <Arrow x1={hotRight ? xa + 20 : xb - 20} y1={yHot} x2={hotRight ? xb - 20 : xa + 20} y2={yHot} cls="eng-flow" />
        <Arrow x1={coldRight ? xa + 20 : xb - 20} y1={yCold} x2={coldRight ? xb - 20 : xa + 20} y2={yCold} cls="eng-cold" />
        <text x={xa - 10} y={yHot + 4} textAnchor="end" className="eng-label">hot in {fmt(ThIn)}</text>
        <text x={coldRight ? xa - 10 : xb + 10} y={yCold + 4} textAnchor={coldRight ? 'end' : 'start'} className="eng-label">
          cold in {fmt(TcIn)}
        </text>
        <Arrow x1={(xa + xb) / 2} y1={yHot + 14} x2={(xa + xb) / 2} y2={yCold - 14} cls="eng-flow" />
        <text x={(xa + xb) / 2 + 12} y={(yHot + yCold) / 2 + 4} className="eng-label">
          Q = {fmt(Q)} W, ε = {fmt(eps)}
        </text>
      </svg>
    </div>
  )
}

// Cross-section of a pipe wall: inner and outer radii, the surface temperatures, and the radial heat flow.
export function CylinderWallDiagram({ r1, r2, T1, T2, q }) {
  const cx = 150
  const cy = H / 2
  const ro = 70
  const ri = (ro * r1) / r2
  const outward = q >= 0
  const rows = [
    ['r1', `${fmt(r1)} m`],
    ['r2', `${fmt(r2)} m`],
    ['T1', fmt(T1)],
    ['T2', fmt(T2)],
    ['q', `${fmt(Math.abs(q))} W`],
  ]

  return (
    <div>
      <p className="text-secondary eng-note">Heat flows radially, from the hotter surface to the cooler one.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Pipe wall cross-section">
        <circle cx={cx} cy={cy} r={ro} className="eng-slab" />
        <circle cx={cx} cy={cy} r={ri} fill="none" className="eng-dim" />
        <Arrow x1={outward ? cx + ri + 4 : cx + ro - 4} y1={cy} x2={outward ? cx + ro - 4 : cx + ri + 4} y2={cy} cls="eng-flow" />
        {rows.map(([name, value], i) => (
          <text key={name} x={cx + ro + 60} y={cy - 40 + i * 20} className="eng-label">
            {name} = {value}
          </text>
        ))}
      </svg>
    </div>
  )
}

// Slider-crank: crank of radius r turning about O, rod l to the piston on the horizontal line.
export function SliderCrankDiagram({ r, l, thetaDeg }) {
  const spin = useSpin(Math.PI / 2, (thetaDeg * Math.PI) / 180)
  const th = spin.angle
  const scale = (W - 120) / (r + l + r)
  const ox = 90
  const oy = H / 2 + 10
  const px = ox + r * scale * Math.cos(th)
  const py = oy - r * scale * Math.sin(th)
  const xPiston = Math.cos(th) * r + Math.sqrt(l * l - r * r * Math.sin(th) * Math.sin(th))
  const sx = ox + xPiston * scale
  const pistonW = 40

  return (
    <div>
      <p className="text-secondary eng-note">Crank O turns; the piston slides on the horizontal line.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Slider-crank mechanism">
        <line x1={ox - 10} y1={oy} x2={W - 20} y2={oy} className="eng-axis" />
        <circle cx={ox} cy={oy} r={4} className="eng-pin" />
        <line x1={ox} y1={oy} x2={px} y2={py} className="eng-rod" />
        <line x1={px} y1={py} x2={sx} y2={oy} className="eng-rod" />
        <circle cx={px} cy={py} r={4} className="eng-pin" />
        <rect x={sx - pistonW / 2} y={oy - 14} width={pistonW} height={28} className="eng-mass" />
        <text x={sx} y={oy + 34} textAnchor="middle" className="eng-label">
          x = {fmt(xPiston)} m
        </text>
      </svg>
      <SpinControl playing={spin.playing} onToggle={spin.toggle} />
      <p className="eng-readout">θ = {fmt(degOf(th))}°</p>
    </div>
  )
}

// Block on an incline: weight, normal force and friction (up the slope) on the block.
// Arrow lengths are for clarity, not to scale.
export function InclineDiagram({ thetaDeg, slides, ball }) {
  const active = Boolean(slides || ball)
  const { t, playing, toggle, scrub } = usePlayback(3, 1, [thetaDeg, slides, ball])
  const th = (thetaDeg * Math.PI) / 180
  const S = Math.min(320, 110 / Math.sin(th))
  const bx = 80
  const by = 125
  const ux = Math.cos(th)
  const uy = -Math.sin(th)
  const nx = -Math.sin(th)
  const ny = -Math.cos(th)
  const cx = bx + S * ux
  const cy = by + S * uy
  // The block starts high on the slope and slides down over the 3 s playback; at rest it sits mid-slope.
  const frac = active ? t / 3 : 0.5
  const sPos = S * (0.5 + 0.3 * (1 - 2 * frac))
  const qx = bx + sPos * ux
  const qy = by + sPos * uy
  const a = 18
  const b = 16
  const gx = qx + b * nx
  const gy = qy + b * ny
  const corner = (s1, s2) => `${gx + s1 * a * ux + s2 * b * nx},${gy + s1 * a * uy + s2 * b * ny}`
  const force = 48

  return (
    <div>
      <p className="text-secondary eng-note">
        {ball ? 'The body rolls down the slope without slipping.' : slides ? 'The block slides down the slope.' : 'The block stays at rest.'}
      </p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Block on an incline with forces">
        <polygon points={`${bx},${by} ${cx},${by} ${cx},${cy}`} className="eng-slab" />
        <line x1={bx - 30} y1={by} x2={cx + 30} y2={by} className="eng-ground" />
        {ball ? (
          <circle cx={gx} cy={gy} r={b + 2} className="eng-mass" />
        ) : (
          <polygon points={[corner(-1, -1), corner(1, -1), corner(1, 1), corner(-1, 1)].join(' ')} className="eng-mass" />
        )}
        <Arrow x1={gx} y1={gy} x2={gx} y2={gy + force} cls="eng-load" />
        <text x={gx + 8} y={gy + force + 4} className="eng-label">mg</text>
        <Arrow x1={gx + b * nx} y1={gy + b * ny} x2={gx + (b + force) * nx} y2={gy + (b + force) * ny} cls="eng-reaction" />
        <text x={gx + (b + force + 10) * nx} y={gy + (b + force + 10) * ny} textAnchor="middle" className="eng-label">N</text>
        <Arrow x1={gx + a * ux} y1={gy + a * uy} x2={gx + (a + force) * ux} y2={gy + (a + force) * uy} cls="eng-cold" />
        <text x={gx + (a + force + 12) * ux} y={gy + (a + force + 12) * uy + 4} textAnchor="middle" className="eng-label">F</text>
        <text x={bx + 60} y={by - 10} className="eng-label">θ = {fmt(thetaDeg)}°</text>
      </svg>
      {active && <Playback playing={playing} onToggle={toggle} T={3} t={t} onScrub={scrub} />}
    </div>
  )
}

// Spokes and a marker on a gear, drawn about the origin so a parent transform turns them.
function Spokes({ r }) {
  return (
    <>
      {[0, 1, 2, 3].map((k) => {
        const a = (k * Math.PI) / 2
        return <line key={k} x1={0} y1={0} x2={r * 0.85 * Math.cos(a)} y2={r * 0.85 * Math.sin(a)} className="eng-dim" />
      })}
      <circle cx={r * 0.7} cy={0} r={3} className="eng-ball" />
    </>
  )
}

// Two meshing spur gears. Pitch radius is proportional to the tooth count.
export function GearPairDiagram({ N1, N2 }) {
  const spin = useSpin(Math.PI / 2, 0)
  const phi = spin.angle
  const rmax = 60
  const m = Math.max(N1, N2)
  const r1 = (rmax * N1) / m
  const r2 = (rmax * N2) / m
  const cy = H / 2 - 10
  const cx1 = W / 2 - (r1 + r2) / 2
  const cx2 = cx1 + r1 + r2
  const teeth = (r, N) => ({ strokeDasharray: `${(2 * Math.PI * r) / (2 * N)} ${(2 * Math.PI * r) / (2 * N)}` })

  return (
    <div>
      <p className="text-secondary eng-note">Driver on the left, driven gear on the right. Gear sizes are drawn to scale.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Two meshing gears">
        <circle cx={cx1} cy={cy} r={r1} className="eng-slab" />
        <circle cx={cx1} cy={cy} r={r1 + 3} fill="none" className="eng-teeth" style={teeth(r1, N1)} />
        <circle cx={cx2} cy={cy} r={r2} className="eng-slab" />
        <circle cx={cx2} cy={cy} r={r2 + 3} fill="none" className="eng-teeth" style={teeth(r2, N2)} />
        <g transform={`translate(${cx1} ${cy}) rotate(${(phi * 180) / Math.PI})`}>
          <Spokes r={r1} />
        </g>
        <g transform={`translate(${cx2} ${cy}) rotate(${(-phi * N1 * 180) / (N2 * Math.PI)})`}>
          <Spokes r={r2} />
        </g>
        <text x={cx1} y={cy + r1 + 16} textAnchor="middle" className="eng-label">N1 = {fmt(N1)}</text>
        <text x={cx2} y={cy + r2 + 16} textAnchor="middle" className="eng-label">N2 = {fmt(N2)}</text>
        <text x={W / 2} y={16} textAnchor="middle" className="eng-label">N2 / N1 = {fmt(N2 / N1)}</text>
      </svg>
      <SpinControl playing={spin.playing} onToggle={spin.toggle} />
    </div>
  )
}

// Thin-walled cylinder with the stresses on a small wall element: hoop (around) and axial (along).
export function VesselDiagram({ hoop, axial }) {
  const cx = 200
  const cy = 62
  const sx = 470
  const sy = 62
  const h = 30

  return (
    <div>
      <p className="text-secondary eng-note">Hoop stress acts around the circumference; axial stress acts along the length.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Thin-walled pressure vessel and wall element">
        <rect x={cx - 90} y={cy - 40} width={180} height={80} className="eng-slab" />
        <ellipse cx={cx + 90} cy={cy} rx={12} ry={40} className="eng-slab" />
        <ellipse cx={cx - 90} cy={cy} rx={12} ry={40} className="eng-slab" />
        <rect x={sx - h} y={sy - h} width={2 * h} height={2 * h} className="eng-slab" />
        <Arrow x1={sx + h + 4} y1={sy} x2={sx + h + 24} y2={sy} cls="eng-reaction" />
        <Arrow x1={sx - h - 4} y1={sy} x2={sx - h - 24} y2={sy} cls="eng-reaction" />
        <Arrow x1={sx} y1={sy - h - 4} x2={sx} y2={sy - h - 24} cls="eng-reaction" />
        <Arrow x1={sx} y1={sy + h + 4} x2={sx} y2={sy + h + 24} cls="eng-reaction" />
        <text x={sx} y={112} textAnchor="middle" className="eng-label">σh (hoop) = {fmt(hoop)} MPa</text>
        <text x={sx} y={130} textAnchor="middle" className="eng-label">σl (axial) = {fmt(axial)} MPa</text>
      </svg>
    </div>
  )
}

// Two bodies on a line, before (top) and after (bottom) the collision. Arrows are velocities, to scale.
export function CollisionDiagram({ m1, v1, m2, v2, v1f, v2f }) {
  const scale = 14
  const clamp = (v) => Math.max(-120, Math.min(120, v * scale))
  const rows = [
    { name: 'before', y: 52, va: [v1, v2], cls: 'eng-reaction' },
    { name: 'after', y: 118, va: [v1f, v2f], cls: 'eng-cold' },
  ]
  const xs = [200, 420]
  const masses = [m1, m2]

  return (
    <div>
      <p className="text-secondary eng-note">Velocity arrows are drawn to scale. Top: before the collision. Bottom: after.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Collision of two bodies">
        {rows.map((row) => (
          <g key={row.name}>
            <text x={20} y={row.y + 4} className="eng-label">{row.name}</text>
            {xs.map((x, i) => (
              <g key={i}>
                <circle cx={x} cy={row.y} r={14} className="eng-slab" />
                {Math.abs(row.va[i]) > 1e-9 && (
                  <Arrow x1={x} y1={row.y} x2={x + clamp(row.va[i])} y2={row.y} cls={row.cls} />
                )}
                <text x={x} y={row.y - 22} textAnchor="middle" className="eng-label">
                  v{i + 1} = {fmt(row.va[i])} m/s
                </text>
                <text x={x} y={row.y + 26} textAnchor="middle" className="eng-label">
                  m{i + 1} = {fmt(masses[i])} kg
                </text>
              </g>
            ))}
          </g>
        ))}
      </svg>
    </div>
  )
}

// Cam and flat-faced follower: the follower sits on the cam, and its position is the displacement s.
// The marker shows the cam angle theta within the rise. Lift is drawn to scale against the rise h.
export function CamDiagram({ h, s, thetaDeg, beta, sAt }) {
  const cx = 150
  const cy = 95
  const R = 40
  // The angle sweeps up through the rise and back down, covering the rise in about 3 s.
  const spin = useSpin((beta * Math.PI) / 180 / 3, (thetaDeg * Math.PI) / 180)
  const period = 2 * beta
  const u = period > 0 ? ((((spin.angle * 180) / Math.PI) % period) + period) % period : 0
  const thDeg = spin.playing && period > 0 ? (u <= beta ? u : period - u) : thetaDeg
  const sNow = spin.playing && sAt ? sAt(thDeg) : s
  const lift = h > 0 ? (sNow / h) * 30 : 0
  const th = (thDeg * Math.PI) / 180
  const mx = cx + R * Math.cos(th)
  const my = cy - R * Math.sin(th)
  const fy = cy - R - lift

  return (
    <div>
      <p className="text-secondary eng-note">The follower rises as the cam turns through the rise angle.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Cam and follower">
        <line x1={cx - 16} y1={8} x2={cx - 16} y2={fy - 14} className="eng-dim" />
        <line x1={cx + 16} y1={8} x2={cx + 16} y2={fy - 14} className="eng-dim" />
        <circle cx={cx} cy={cy} r={R} className="eng-slab" />
        <circle cx={cx} cy={cy} r={3} className="eng-pin" />
        <circle cx={mx} cy={my} r={4} className="eng-ball" />
        <rect x={cx - 16} y={fy - 14} width={32} height={14} className="eng-mass" />
        <text x={cx + 30} y={fy - 4} className="eng-label">s = {fmt(sNow)} m</text>
        <text x={cx + 30} y={cy + 4} className="eng-label">θ = {fmt(thDeg)}°</text>
      </svg>
      <SpinControl playing={spin.playing} onToggle={spin.toggle} />
    </div>
  )
}

// Uniform circular motion: the body's velocity is tangent to the circle, and its acceleration points to the centre.
// Arrow lengths are for clarity, not to scale.
export function CircularDiagram({ r, v, a }) {
  // The turn rate is for show, not to scale with v / r.
  const spin = useSpin(Math.PI / 2, 0)
  const cx = 200
  const cy = 75
  const R = 55
  const phi = spin.angle
  const bx = cx + R * Math.cos(phi)
  const by = cy - R * Math.sin(phi)
  // Unit directions of the velocity (tangent) and the acceleration (towards the centre).
  const vdx = -Math.sin(phi)
  const vdy = -Math.cos(phi)
  const adx = -Math.cos(phi)
  const ady = Math.sin(phi)

  return (
    <div>
      <p className="text-secondary eng-note">The velocity is tangent to the path; the acceleration points to the centre.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Uniform circular motion">
        <circle cx={cx} cy={cy} r={R} fill="none" className="eng-dim" />
        <circle cx={cx} cy={cy} r={3} className="eng-pin" />
        <line x1={cx} y1={cy} x2={bx} y2={by} className="eng-dim" />
        <text x={cx + R / 2} y={cy - 6} textAnchor="middle" className="eng-label">r = {fmt(r)} m</text>
        <circle cx={bx} cy={by} r={5} className="eng-ball" />
        <Arrow x1={bx} y1={by} x2={bx + 42 * vdx} y2={by + 42 * vdy} cls="eng-reaction" />
        <Arrow x1={bx} y1={by} x2={bx + 42 * adx} y2={by + 42 * ady} cls="eng-cold" />
        <text x={340} y={40} className="eng-label">v = {fmt(v)} m/s, along the path</text>
        <text x={340} y={62} className="eng-label">a = {fmt(a)} m/s², towards the centre</text>
      </svg>
      <SpinControl playing={spin.playing} onToggle={spin.toggle} />
    </div>
  )
}

// Cross-section with its centroidal axes. Dimensions are in mm and drawn to scale.
export function SectionDiagram({ shape, b, h, d, D }) {
  const cx = 200
  const cy = 75
  const axes = (half) => (
    <>
      <line x1={cx - half} y1={cy} x2={cx + half} y2={cy} className="eng-dim" strokeDasharray="4 4" />
      <line x1={cx} y1={cy - half} x2={cx} y2={cy + half} className="eng-dim" strokeDasharray="4 4" />
    </>
  )

  let shapeEl
  let label
  if (shape === 'rect') {
    const scale = 110 / Math.max(b, h)
    const w = b * scale
    const hh = h * scale
    shapeEl = <rect x={cx - w / 2} y={cy - hh / 2} width={w} height={hh} className="eng-slab" />
    label = (
      <>
        <text x={cx} y={cy + hh / 2 + 16} textAnchor="middle" className="eng-label">b = {fmt(b)} mm</text>
        <text x={cx + w / 2 + 8} y={cy + 4} className="eng-label">h = {fmt(h)} mm</text>
      </>
    )
  } else if (shape === 'circle') {
    const R = 55
    shapeEl = <circle cx={cx} cy={cy} r={R} className="eng-slab" />
    label = <text x={cx} y={cy + R + 16} textAnchor="middle" className="eng-label">d = {fmt(d)} mm</text>
  } else {
    const R = 55
    const ri = (R * d) / D
    shapeEl = (
      <path
        fillRule="evenodd"
        d={`M${cx - R} ${cy} a${R} ${R} 0 1 0 ${2 * R} 0 a${R} ${R} 0 1 0 ${-2 * R} 0 Z M${cx - ri} ${cy} a${ri} ${ri} 0 1 0 ${2 * ri} 0 a${ri} ${ri} 0 1 0 ${-2 * ri} 0 Z`}
        className="eng-slab"
      />
    )
    label = (
      <text x={cx} y={cy + R + 16} textAnchor="middle" className="eng-label">
        D = {fmt(D)} mm, d = {fmt(d)} mm
      </text>
    )
  }

  return (
    <div>
      <p className="text-secondary eng-note">Cross-section with its centroidal axes.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Cross-section">
        {shapeEl}
        {axes(80)}
        {label}
      </svg>
    </div>
  )
}

// Four-bar linkage: ground O2–O4 fixed, crank O2–A, coupler A–B, follower O4–B. Drawn to scale.
export function FourBarDiagram({ a, b, c, d, p, branch, theta }) {
  const spin = useSpin(Math.PI / 4, (theta * Math.PI) / 180)
  const cur = spin.playing ? fourBar({ a, b, c, d, thetaDeg: degOf(spin.angle), branch }) : p
  // Scale from the whole range of motion, so the drawing does not jump as the crank turns.
  const env = useMemo(() => {
    const xs = [0, d]
    const ys = [0, 0]
    for (let k = 0; k < 360; k += 3) {
      const q = fourBar({ a, b, c, d, thetaDeg: k, branch })
      if (q.reachable === 1) {
        xs.push(q.ax, q.bx)
        ys.push(q.ay, q.by)
      }
    }
    return { minx: Math.min(...xs), maxx: Math.max(...xs), miny: Math.min(...ys), maxy: Math.max(...ys) }
  }, [a, b, c, d, branch])
  const pts = { O2: [0, 0], A: [cur.ax, cur.ay], B: [cur.bx, cur.by], O4: [d, 0] }
  const { minx, maxx, miny, maxy } = env
  if (cur.reachable !== 1) {
    return (
      <div>
        <p className="text-secondary eng-note">The coupler cannot reach the follower at this crank angle.</p>
        <SpinControl playing={spin.playing} onToggle={spin.toggle} />
      </div>
    )
  }
  const s = Math.min((W - 80) / (maxx - minx || 1), (H - 50) / (maxy - miny || 1))
  const P = (k) => [40 + (pts[k][0] - minx) * s, H - 25 - (pts[k][1] - miny) * s]
  const [x2, y2] = P('O2')
  const [xa, ya] = P('A')
  const [xb, yb] = P('B')
  const [x4, y4] = P('O4')
  const mid = (p1, p2) => [(p1[0] + p2[0]) / 2 + 8, (p1[1] + p2[1]) / 2 - 6]
  const labelAt = (name, value, p1, p2) => {
    const [tx, ty] = mid(p1, p2)
    return (
      <text x={tx} y={ty} className="eng-label">
        {name} = {fmt(value)} m
      </text>
    )
  }

  return (
    <div>
      <p className="text-secondary eng-note">Ground O2–O4 is fixed. The crank turns about O2.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Four-bar linkage">
        <line x1={x2} y1={y2} x2={x4} y2={y4} className="eng-ground" />
        <line x1={x2} y1={y2} x2={xa} y2={ya} className="eng-rod" />
        <line x1={xa} y1={ya} x2={xb} y2={yb} className="eng-rod" />
        <line x1={xb} y1={yb} x2={x4} y2={y4} className="eng-rod" />
        <circle cx={x2} cy={y2} r={5} className="eng-pin" />
        <circle cx={x4} cy={y4} r={5} className="eng-pin" />
        <circle cx={xa} cy={ya} r={5} className="eng-ball" />
        <circle cx={xb} cy={yb} r={5} className="eng-ball" />
        {labelAt('a', a, [x2, y2], [xa, ya])}
        {labelAt('b', b, [xa, ya], [xb, yb])}
        {labelAt('c', c, [xb, yb], [x4, y4])}
        {labelAt('d', d, [x2, y2], [x4, y4])}
      </svg>
      <SpinControl playing={spin.playing} onToggle={spin.toggle} />
      <p className="eng-readout">θ2 = {fmt(spin.playing ? degOf(spin.angle) : theta)}°</p>
    </div>
  )
}

// Venturi: the pipe narrows to the throat and widens again. Drawn to scale against D1.
export function VenturiDiagram({ dP, D1, D2 }) {
  const cy = 75
  const half = 50
  const th = (half * D2) / D1

  return (
    <div>
      <p className="text-secondary eng-note">Flow speeds up in the throat, so the pressure there drops.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Venturi pipe">
        <polygon
          points={`40,${cy - half} 200,${cy - half} 240,${cy - th} 400,${cy - th} 440,${cy - half} 600,${cy - half} 600,${cy + half} 440,${cy + half} 400,${cy + th} 240,${cy + th} 200,${cy + half} 40,${cy + half}`}
          className="eng-slab"
        />
        <Arrow x1={80} y1={cy} x2={160} y2={cy} cls="eng-flow" />
        <Arrow x1={260} y1={cy} x2={380} y2={cy} cls="eng-flow" />
        <Arrow x1={480} y1={cy} x2={560} y2={cy} cls="eng-flow" />
        <text x={120} y={cy - half - 8} textAnchor="middle" className="eng-label">D1 = {fmt(D1)} m</text>
        <text x={320} y={cy - th - 8} textAnchor="middle" className="eng-label">D2 = {fmt(D2)} m</text>
        <text x={320} y={cy + half + 22} textAnchor="middle" className="eng-label">ΔP = {fmt(dP)} Pa</text>
      </svg>
    </div>
  )
}

// Planetary gear: sun in the middle, planet meshing with the sun and the internal ring. Drawn to scale.
export function PlanetaryDiagram({ NS, NR }) {
  const spin = useSpin(Math.PI / 3, 0)
  const cx = 200
  const cy = H / 2
  const rR = 70
  const rS = (rR * NS) / NR
  const rP = (rR - rS) / 2
  // The planet centre moves on a circle of radius rS + rP as the carrier arm turns.
  const dist = rS + rP
  const px = cx + dist * Math.cos(spin.angle)
  const py = cy - dist * Math.sin(spin.angle)

  return (
    <div>
      <p className="text-secondary eng-note">Sun in the centre, planet between the sun and the ring. The carrier arm links the planet to the centre.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Planetary gear train">
        <circle cx={cx} cy={cy} r={rR} fill="none" className="eng-teeth" style={{ strokeWidth: 4 }} />
        <circle cx={cx} cy={cy} r={rS} className="eng-slab" />
        <circle cx={px} cy={py} r={rP} className="eng-slab" />
        <line x1={cx} y1={cy} x2={px} y2={py} className="eng-rod" />
        <circle cx={cx} cy={cy} r={3} className="eng-pin" />
        <circle cx={px} cy={py} r={3} className="eng-pin" />
        <text x={cx + 320} y={cy - 40} className="eng-label">Sun N_S = {fmt(NS)}</text>
        <text x={cx + 320} y={cy - 20} className="eng-label">Ring N_R = {fmt(NR)}</text>
        <text x={cx + 320} y={cy} className="eng-label">Planet N_P = {fmt((NR - NS) / 2)}</text>
        <text x={cx + 320} y={cy + 20} className="eng-label">Carrier arm</text>
      </svg>
      <SpinControl playing={spin.playing} onToggle={spin.toggle} />
    </div>
  )
}

// Isolator: a mass on a spring and damper, driven by F0 cos(ωt). The support carries the transmitted force.
export function IsolationDiagram({ F0, TR, force, r }) {
  return (
    <div>
      <p className="text-secondary eng-note">The mass is driven by F0 and the spring and damper pass part of the force to the support.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Vibration isolator">
        <rect x={150} y={50} width={80} height={30} className="eng-mass" />
        <path d="M170 80 L170 88 L160 92 L180 100 L160 108 L180 116 L170 120 L170 125" className="eng-spring" />
        <line x1={208} y1={80} x2={208} y2={125} className="eng-rod" />
        <rect x={200} y={88} width={16} height={26} className="eng-cylinder" />
        <line x1={30} y1={125} x2={330} y2={125} className="eng-ground" />
        <Arrow x1={236} y1={65} x2={290} y2={65} cls="eng-load" />
        <text x={298} y={69} className="eng-label">F0 = {fmt(F0)} N</text>
        <text x={140} y={104} textAnchor="end" className="eng-label">k</text>
        <text x={226} y={104} className="eng-label">c</text>
        <text x={360} y={60} className="eng-label">r = ω / ωn = {fmt(r)}</text>
        <text x={360} y={80} className="eng-label">TR = {fmt(TR)}</text>
        <text x={360} y={100} className="eng-label">Transmitted force = {fmt(force)} N</text>
      </svg>
    </div>
  )
}

// Tank of liquid: the depth h below the free surface sets the gauge pressure rho g h. Schematic, not to scale.
export function HydrostaticDiagram({ h, gauge }) {
  const top = 40
  const bottom = 130
  return (
    <div>
      <p className="text-secondary eng-note">Pressure rises linearly with depth.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Liquid in a tank">
        <rect x={200} y={top} width={240} height={bottom - top} className="eng-cylinder" />
        <rect x={200} y={top} width={240} height={bottom - top} fill="var(--accent)" fillOpacity={0.15} />
        <line x1={190} y1={top} x2={450} y2={top} className="eng-rod" />
        <Arrow x1={230} y1={top} x2={230} y2={bottom} cls="eng-reaction" />
        <text x={218} y={(top + bottom) / 2 + 4} textAnchor="end" className="eng-label">h = {fmt(h)} m</text>
        <text x={320} y={bottom + 18} textAnchor="middle" className="eng-label">gauge pressure = {fmt(gauge)} Pa</text>
      </svg>
    </div>
  )
}

// PID controller in closed loop: the error e = r − y feeds three parallel terms, which are summed into the plant.
export function PIDDiagram() {
  const boxes = [
    ['Kp', 45],
    ['Ki / s', 75],
    ['Kd s', 105],
  ]

  return (
    <div>
      <p className="text-secondary eng-note">Error e = r − y. The proportional, integral and derivative terms act on the error in parallel and are summed.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="PID controller block diagram">
        <Arrow x1={10} y1={75} x2={46} y2={75} cls="eng-flow" />
        <text x={18} y={66} className="eng-label">r</text>
        <circle cx={60} cy={75} r={12} className="eng-slab" />
        <line x1={72} y1={75} x2={110} y2={75} className="eng-rod" />
        <line x1={110} y1={45} x2={110} y2={105} className="eng-rod" />
        {boxes.map(([name, y]) => (
          <g key={name}>
            <Arrow x1={110} y1={y} x2={128} y2={y} cls="eng-flow" />
            <rect x={130} y={y - 12} width={90} height={24} className="eng-slab" />
            <text x={175} y={y + 4} textAnchor="middle" className="eng-label">{name}</text>
            <line x1={220} y1={y} x2={300} y2={y} className="eng-rod" />
          </g>
        ))}
        <line x1={300} y1={45} x2={300} y2={105} className="eng-rod" />
        <line x1={300} y1={75} x2={318} y2={75} className="eng-rod" />
        <circle cx={330} cy={75} r={12} className="eng-slab" />
        <Arrow x1={342} y1={75} x2={358} y2={75} cls="eng-flow" />
        <rect x={360} y={55} width={90} height={40} className="eng-slab" />
        <text x={405} y={79} textAnchor="middle" className="eng-label">Plant</text>
        <Arrow x1={450} y1={75} x2={530} y2={75} cls="eng-flow" />
        <text x={540} y={79} className="eng-label">y</text>
        <line x1={490} y1={75} x2={490} y2={130} className="eng-rod" />
        <line x1={490} y1={130} x2={330} y2={130} className="eng-rod" />
        <Arrow x1={330} y1={130} x2={330} y2={88} cls="eng-flow" />
        <text x={338} y={110} className="eng-label">−</text>
      </svg>
    </div>
  )
}

// Two pipes between the same two junctions. Both carry the same head loss h. Pipe thickness is drawn to scale.
export function ParallelPipesDiagram({ Q, D1, D2, r }) {
  const top = 35
  const bottom = 115
  const dmax = Math.max(D1, D2)
  const w1 = 6 + (14 * D1) / dmax
  const w2 = 6 + (14 * D2) / dmax

  return (
    <div>
      <p className="text-secondary eng-note">The total flow splits between the two pipes. Both pipes lose the same head h.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Two pipes in parallel">
        <Arrow x1={20} y1={75} x2={76} y2={75} cls="eng-flow" />
        <text x={24} y={64} className="eng-label">Q = {fmt(Q)} m³/s</text>
        <line x1={80} y1={top} x2={80} y2={bottom} className="eng-rod" />
        <line x1={560} y1={top} x2={560} y2={bottom} className="eng-rod" />
        <path d={`M80 ${top} L560 ${top}`} className="eng-teeth" style={{ strokeWidth: w1 }} />
        <path d={`M80 ${bottom} L560 ${bottom}`} className="eng-teeth" style={{ strokeWidth: w2 }} />
        <Arrow x1={300} y1={top} x2={340} y2={top} cls="eng-flow" />
        <Arrow x1={300} y1={bottom} x2={340} y2={bottom} cls="eng-flow" />
        <text x={320} y={top - 12} textAnchor="middle" className="eng-label">Q1 = {fmt(r.Q1)} m³/s</text>
        <text x={320} y={bottom + 22} textAnchor="middle" className="eng-label">Q2 = {fmt(r.Q2)} m³/s</text>
        <text x={320} y={79} textAnchor="middle" className="eng-label">h = {fmt(r.h)} m</text>
        <Arrow x1={564} y1={75} x2={620} y2={75} cls="eng-flow" />
        <text x={600} y={64} textAnchor="middle" className="eng-label">out</text>
      </svg>
    </div>
  )
}

// Shaft with one disk: simply supported between two bearings, or a cantilever fixed at the left end.
// Drawn to scale along the length L; the disk sits at distance a from the left bearing.
export function ShaftDiagram({ simple, a, L, m }) {
  const x0 = 60
  const x1 = 580
  const y = 75
  const xd = simple ? x0 + (a / L) * (x1 - x0) : x1

  return (
    <div>
      <p className="text-secondary eng-note">
        {simple ? 'Simply supported shaft, with the disk between the two bearings.' : 'Cantilever shaft, fixed at the left end, with the disk at the free end.'}
      </p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${W} ${H}`} role="img" aria-label="Shaft with a disk">
        <line x1={x0} y1={y} x2={x1} y2={y} className="eng-rod" />
        {simple ? (
          <>
            <polygon points={`${x0},${y + 4} ${x0 - 12},${y + 26} ${x0 + 12},${y + 26}`} className="eng-pin" />
            <polygon points={`${x1},${y + 4} ${x1 - 12},${y + 26} ${x1 + 12},${y + 26}`} className="eng-pin" />
          </>
        ) : (
          <rect x={x0 - 10} y={y - 30} width={10} height={60} className="eng-wall" />
        )}
        <rect x={xd - 10} y={y - 28} width={20} height={56} className="eng-mass" />
        <text x={xd} y={y - 36} textAnchor="middle" className="eng-label">m = {fmt(m)} kg</text>
        <text x={(x0 + x1) / 2} y={y + 44} textAnchor="middle" className="eng-label">L = {fmt(L)} m</text>
        {simple && (
          <text x={(x0 + xd) / 2} y={y + 60} textAnchor="middle" className="eng-label">a = {fmt(a)} m</text>
        )}
      </svg>
    </div>
  )
}

const MW = 640
const MH = 170
const MY = 72 // centre line of the mass
const MX = 380 // equilibrium centre of the mass
const PX_PER_M = 1000

// Response of a mass released from rest a distance x0 from equilibrium.
function releaseResponse(tt, wn, zeta, x0) {
  if (Math.abs(zeta - 1) < 1e-9) return x0 * Math.exp(-wn * tt) * (1 + wn * tt)
  if (zeta < 1) {
    const wd = wn * Math.sqrt(1 - zeta * zeta)
    return x0 * Math.exp(-zeta * wn * tt) * (Math.cos(wd * tt) + (zeta / Math.sqrt(1 - zeta * zeta)) * Math.sin(wd * tt))
  }
  const r = Math.sqrt(zeta * zeta - 1)
  const s1 = wn * (-zeta + r)
  const s2 = wn * (-zeta - r)
  return (x0 * (s1 * Math.exp(s2 * tt) - s2 * Math.exp(s1 * tt))) / (s1 - s2)
}

// Mass on a spring with a damper, released from rest 0.1 m from equilibrium.
// The playback covers the part of the response that is still visible, in about 8 seconds.
export function MassSpringDiagram({ m, k, c, wn, zeta }) {
  const x0 = 0.1
  const decay = zeta < 1 ? zeta * wn : wn * (zeta - Math.sqrt(zeta * zeta - 1))
  const Tshow = Math.min(decay > 0 ? 8 / decay : Infinity, (20 * 2 * Math.PI) / wn)
  const { t, playing, toggle, scrub } = usePlayback(Tshow, Tshow / 8, [m, k, c])
  const x = (tt) => releaseResponse(tt, wn, zeta, x0)
  const N = 200
  const xs = Array.from({ length: N + 1 }, (_, i) => (Tshow * i) / N)
  const ys = xs.map((tt) => x(tt))

  const xm = MX + x(t) * PX_PER_M
  const springY = MY - 12
  const springLeft = 42
  const massLeft = xm - 30
  const coils = 14
  const spring = Array.from({ length: coils + 1 }, (_, i) => {
    const px = springLeft + ((massLeft - springLeft) * i) / coils
    const py = i === 0 || i === coils ? springY : springY + (i % 2 ? -6 : 6)
    return `${i === 0 ? 'M' : 'L'}${px.toFixed(1)} ${py}`
  }).join(' ')

  return (
    <div>
      <p className="text-secondary eng-note">Released from rest 0.1 m from equilibrium.</p>
      <svg className="eng-plot eng-schematic" viewBox={`0 0 ${MW} ${MH}`} role="img" aria-label="Mass on a spring and damper">
        <rect x={30} y={MY - 45} width={12} height={90} className="eng-wall" />
        <path d={spring} className="eng-spring" />
        <text x={76} y={MY - 24} textAnchor="middle" className="eng-label">k</text>
        <line x1={springLeft} y1={MY + 12} x2={110} y2={MY + 12} className="eng-rod" />
        <rect x={110} y={MY + 1} width={70} height={22} className="eng-cylinder" />
        <line x1={165} y1={MY + 1} x2={165} y2={MY + 23} className="eng-rod" />
        <text x={135} y={MY + 16} textAnchor="middle" className="eng-label">c</text>
        <line x1={180} y1={MY + 12} x2={massLeft} y2={MY + 12} className="eng-rod" />
        <line x1={MX} y1={MY - 70} x2={MX} y2={MY + 25} className="eng-axis" />
        <text x={MX} y={MY - 76} textAnchor="middle" className="eng-label">
          equilibrium
        </text>
        <line x1={30} y1={MY + 25} x2={MW - 30} y2={MY + 25} className="eng-ground" />
        <rect x={xm - 30} y={MY - 25} width={60} height={50} className="eng-mass" />
      </svg>
      <Playback playing={playing} onToggle={toggle} T={Tshow} t={t} onScrub={scrub} />
      <p className="eng-readout">
        t = {fmt(t)} s · x = {fmt(x(t))} m
      </p>
      <Plot xs={xs} ys={ys} xLabel="t (s)" yLabel="x (m)" />
    </div>
  )
}
