import { useEffect, useRef, useState } from 'react'
import { Pause, Play } from 'lucide-react'
import { fmt } from './common.jsx'
import Plot from './plot.jsx'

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
  const springY = MY + 10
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
        <line x1={springLeft} y1={MY - 14} x2={110} y2={MY - 14} className="eng-rod" />
        <rect x={110} y={MY - 28} width={70} height={22} className="eng-cylinder" />
        <line x1={180} y1={MY - 14} x2={massLeft} y2={MY - 14} className="eng-rod" />
        <path d={spring} className="eng-spring" />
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
