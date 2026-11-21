import { useEffect, useMemo, useRef } from 'react'
import { findContact, theta2Of } from './geometry/mesh.js'
import { deg } from './geometry/involute.js'
import { bandWheel, SPEED_BANDS } from './wheel.js'

// Drawing stage for the gear studio: canvas renderer, pan/zoom camera and the
// overlay toolbar. Ported from the standalone Spur Gear Studio app.

// Overlay toggles (keys of DEFAULT_OVERLAYS)
export const DEFAULT_OVERLAYS = {
  grid: true,
  pitch: true,
  base: true,
  loa: true,
  contact: true,
  velocity: true,
  labels: true,
}

const CHIPS = [
  ['grid', 'Grid', '#8aa0b8'],
  ['pitch', 'Pitch', '#38bdf8'],
  ['base', 'Base', '#f4a261'],
  ['loa', 'Action line', '#ef476f'],
  ['contact', 'Contact', '#ffd166'],
  ['velocity', 'Velocity', '#06d6a0'],
  ['labels', 'Labels', '#e6edf5'],
]

// Camera: s = px per mm; cx, cy = world point at the canvas centre
const clamp = (v, a, b) => Math.min(b, Math.max(a, v))

function gearPath(g) {
  const p = new Path2D()
  const pts = g.outline
  p.moveTo(pts[0].x, pts[0].y)
  for (let i = 1; i < pts.length; i++) p.lineTo(pts[i].x, pts[i].y)
  p.closePath()
  if (g.p.bore > 0.05) p.arc(0, 0, g.p.bore / 2, 0, Math.PI * 2)
  return p
}

function niceStep(raw) {
  const p = 10 ** Math.floor(Math.log10(raw))
  const r = raw / p
  return (r < 1.5 ? 1 : r < 3.5 ? 2 : r < 7.5 ? 5 : 10) * p
}

function drawFrame(cv, cam, th1, th2, m, path1, path2, trail) {
  const dpr = window.devicePixelRatio || 1
  const W = cv.clientWidth, H = cv.clientHeight
  if (!W || !H) return
  if (cv.width !== Math.round(W * dpr) || cv.height !== Math.round(H * dpr)) {
    cv.width = Math.round(W * dpr)
    cv.height = Math.round(H * dpr)
  }
  const ctx = cv.getContext('2d')
  if (!ctx) return

  const { g1, g2, mesh, overlays } = m
  const px = (n) => n / cam.s
  const SX = (wx) => (wx - cam.cx) * cam.s + W / 2
  const SY = (wy) => H / 2 - (wy - cam.cy) * cam.s
  const labels = []
  const a = mesh.a

  ctx.setTransform(dpr, 0, 0, dpr, 0, 0)
  ctx.fillStyle = '#0a0f16'
  ctx.fillRect(0, 0, W, H)
  ctx.setTransform(cam.s * dpr, 0, 0, -cam.s * dpr, (W / 2 - cam.cx * cam.s) * dpr, (H / 2 + cam.cy * cam.s) * dpr)
  const line = (w) => { ctx.lineWidth = px(w) }

  // ---- grid
  if (overlays.grid) {
    const step = niceStep(90 / cam.s)
    const mj = step * 5
    const x0 = cam.cx - W / 2 / cam.s, x1 = cam.cx + W / 2 / cam.s
    const y0 = cam.cy - H / 2 / cam.s, y1 = cam.cy + H / 2 / cam.s
    ctx.beginPath()
    for (let x = Math.ceil(x0 / step) * step; x <= x1; x += step) { ctx.moveTo(x, y0); ctx.lineTo(x, y1) }
    for (let y = Math.ceil(y0 / step) * step; y <= y1; y += step) { ctx.moveTo(x0, y); ctx.lineTo(x1, y) }
    line(1); ctx.strokeStyle = '#101b28'; ctx.stroke()
    ctx.beginPath()
    for (let x = Math.ceil(x0 / mj) * mj; x <= x1; x += mj) { ctx.moveTo(x, y0); ctx.lineTo(x, y1) }
    for (let y = Math.ceil(y0 / mj) * mj; y <= y1; y += mj) { ctx.moveTo(x0, y); ctx.lineTo(x1, y) }
    line(1); ctx.strokeStyle = '#152535'; ctx.stroke()
    ctx.fillStyle = '#31485f'
    ctx.font = `${px(10.5)}px ui-monospace, Consolas, monospace`
    ctx.textAlign = 'left'
    for (let x = Math.ceil(x0 / mj) * mj; x <= x1; x += mj) {
      if (Math.abs(x) < step / 2) continue
      ctx.fillText(`${+x.toFixed(2)}`, x + px(4), y0 + px(14))
    }
  }

  // ---- center line
  const ext = 0.2 * Math.max(g1.ra, g2.ra)
  ctx.setLineDash([px(7), px(6)])
  line(1); ctx.strokeStyle = '#22384e'
  ctx.beginPath(); ctx.moveTo(-ext, 0); ctx.lineTo(a + ext, 0); ctx.stroke()
  ctx.setLineDash([])
  ctx.strokeStyle = '#31485f'; line(1.2)
  for (const [cx, cy] of [[0, 0], [a, 0]]) {
    ctx.beginPath()
    ctx.moveTo(cx - px(7), cy); ctx.lineTo(cx + px(7), cy)
    ctx.moveTo(cx, cy - px(7)); ctx.lineTo(cx, cy + px(7))
    ctx.stroke()
  }

  // ---- gears
  const drawGear = (gx, th, path, ra, bore) => {
    ctx.save()
    ctx.translate(gx, 0)
    ctx.rotate(th)
    const grad = ctx.createLinearGradient(0, -ra, 0, ra)
    grad.addColorStop(0, '#2b3d53')
    grad.addColorStop(0.5, '#22334a')
    grad.addColorStop(1, '#1a2939')
    ctx.fillStyle = grad
    ctx.fill(path, 'evenodd')
    ctx.strokeStyle = '#64809f'
    line(1.4)
    ctx.stroke(path)
    // spin indicator tick
    ctx.strokeStyle = 'rgba(120,150,180,0.5)'
    line(1)
    ctx.beginPath()
    ctx.moveTo(bore / 2 + px(2), 0)
    ctx.lineTo(ra * 0.5, 0)
    ctx.stroke()
    ctx.restore()
  }
  drawGear(0, th1, path1, g1.ra, g1.p.bore)
  drawGear(a, th2, path2, g2.ra, g2.p.bore)

  // ---- circles
  const ring = (cx, r, color, dash, w = 1.2) => {
    ctx.beginPath(); ctx.arc(cx, 0, r, 0, Math.PI * 2)
    if (dash) ctx.setLineDash(dash)
    line(w); ctx.strokeStyle = color; ctx.stroke()
    ctx.setLineDash([])
  }
  ring(0, g1.ra, 'rgba(64,88,112,0.8)', null, 1)
  ring(0, g1.rf, 'rgba(64,88,112,0.45)', null, 1)
  ring(a, g2.ra, 'rgba(64,88,112,0.8)', null, 1)
  ring(a, g2.rf, 'rgba(64,88,112,0.45)', null, 1)
  if (overlays.pitch) {
    ring(0, mesh.r1w, 'rgba(56,189,248,0.9)', [px(8), px(6)])
    ring(a, mesh.r2w, 'rgba(56,189,248,0.9)', [px(8), px(6)])
    if (Math.abs(mesh.a - mesh.aStd) > 1e-6) {
      ring(0, g1.r, 'rgba(56,189,248,0.3)', [px(2.5), px(4.5)])
      ring(a, g2.r, 'rgba(56,189,248,0.3)', [px(2.5), px(4.5)])
    }
  }
  if (overlays.base) {
    ring(0, g1.rb, 'rgba(244,162,97,0.85)', [px(4), px(5)])
    ring(a, g2.rb, 'rgba(244,162,97,0.85)', [px(4), px(5)])
  }

  // ---- line of action
  if (overlays.loa) {
    const P = mesh.P, d = mesh.laDir
    const L = Math.max(Math.abs(mesh.laT0), Math.abs(mesh.laT1)) + 0.3 * g1.m
    ctx.strokeStyle = 'rgba(239,71,111,0.25)'
    line(1)
    ctx.beginPath()
    ctx.moveTo(P.x - d.x * L, P.y - d.y * L)
    ctx.lineTo(P.x + d.x * L, P.y + d.y * L)
    ctx.moveTo(P.x + d.x * L, P.y + d.y * L)
    ctx.lineTo(P.x - d.x * L, P.y - d.y * L)
    ctx.stroke()
    // active segment (upper + mirrored lower)
    const A0x = P.x + d.x * mesh.laT0, A0y = P.y + d.y * mesh.laT0
    const A1x = P.x + d.x * mesh.laT1, A1y = P.y + d.y * mesh.laT1
    const nx = d.y, ny = -d.x
    for (const mir of [1, -1]) {
      ctx.strokeStyle = mir === 1 ? 'rgba(239,71,111,0.95)' : 'rgba(239,71,111,0.55)'
      line(2.4)
      ctx.beginPath()
      ctx.moveTo(A0x, mir * A0y)
      ctx.lineTo(A1x, mir * A1y)
      ctx.stroke()
      line(1.4)
      ctx.beginPath()
      ctx.moveTo(A0x - nx * px(4), mir * A0y - ny * px(4))
      ctx.lineTo(A0x + nx * px(4), mir * A0y + ny * px(4))
      ctx.moveTo(A1x - nx * px(4), mir * A1y - ny * px(4))
      ctx.lineTo(A1x + nx * px(4), mir * A1y + ny * px(4))
      ctx.stroke()
    }
    // pitch point
    ctx.beginPath(); ctx.arc(P.x, P.y, px(3), 0, Math.PI * 2)
    ctx.fillStyle = '#e6edf5'; ctx.fill()
    // operating pressure angle arc
    const rr = clamp(0.45 * Math.min(mesh.r1w, mesh.r2w), 3 * g1.m, 80)
    ctx.beginPath(); ctx.arc(P.x, P.y, rr, Math.PI / 2, Math.PI / 2 + mesh.alphaW, false)
    line(1.3); ctx.strokeStyle = '#f4a261'; ctx.stroke()
    const mid = Math.PI / 2 + mesh.alphaW / 2
    const lr = rr + 22 / cam.s
    labels.push({
      x: SX(P.x + lr * Math.cos(mid)) + 6,
      y: SY(P.y + lr * Math.sin(mid)) - 6,
      text: `α′ = ${deg(mesh.alphaW).toFixed(1)}°`,
      color: '#f4a261',
    })
  }

  // ---- contact point
  if (overlays.contact) {
    const c = findContact(mesh, th1, th2)
    if (c) {
      if (c.gap < 0.05 * g1.m) {
        const last = trail[trail.length - 1]
        if (m.running && (!last || (last.x - c.x) ** 2 + (last.y - c.y) ** 2 > 0.0005)) {
          trail.push({ x: c.x, y: c.y })
          if (trail.length > 48) trail.shift()
        }
        for (let i = 0; i < trail.length; i++) {
          const t = trail[i]
          ctx.beginPath(); ctx.arc(t.x, t.y, px(2.2), 0, Math.PI * 2)
          ctx.fillStyle = `rgba(255,209,102,${((i / trail.length) ** 2 * 0.45).toFixed(3)})`
          ctx.fill()
        }
        ctx.beginPath(); ctx.arc(c.x, c.y, px(7.5), 0, Math.PI * 2)
        ctx.fillStyle = 'rgba(255,209,102,0.16)'; ctx.fill()
        ctx.beginPath(); ctx.arc(c.x, c.y, px(3.2), 0, Math.PI * 2)
        ctx.fillStyle = '#ffd166'; ctx.fill()
        line(1); ctx.strokeStyle = 'rgba(255,209,102,0.75)'
        ctx.beginPath()
        ctx.moveTo(c.x - px(11), c.y); ctx.lineTo(c.x + px(11), c.y)
        ctx.moveTo(c.x, c.y - px(11)); ctx.lineTo(c.x, c.y + px(11))
        ctx.stroke()
      } else {
        ctx.beginPath(); ctx.arc(c.x, c.y, px(3.4), 0, Math.PI * 2)
        line(1.2); ctx.strokeStyle = 'rgba(255,209,102,0.6)'; ctx.stroke()
        labels.push({ x: SX(c.x) + 12, y: SY(c.y) - 10, text: `clear ${c.gap.toFixed(3)} mm`, color: '#ffd166' })
      }
    }
  }

  // ---- pitch-line velocity
  if (overlays.velocity) {
    const P = mesh.P
    const vdir = m.dir
    const L = px(56)
    line(1.6); ctx.strokeStyle = 'rgba(6,214,160,0.9)'
    ctx.beginPath()
    ctx.moveTo(P.x, P.y - vdir * L)
    ctx.lineTo(P.x, P.y + vdir * L)
    ctx.stroke()
    const ah = px(7)
    for (const [yy, sgn] of [[P.y + vdir * L, vdir], [P.y - vdir * L, -vdir]]) {
      ctx.beginPath()
      ctx.moveTo(P.x, yy)
      ctx.lineTo(P.x - ah * 0.6, yy - sgn * ah)
      ctx.lineTo(P.x + ah * 0.6, yy - sgn * ah)
      ctx.closePath()
      ctx.fillStyle = 'rgba(6,214,160,0.9)'; ctx.fill()
    }
    const v = (2 * Math.PI * m.n1 / 60) * mesh.r1w / 1000
    labels.push({
      x: SX(P.x) + 12,
      y: SY(P.y + vdir * L) + (vdir > 0 ? -4 : 12),
      text: `v = ${v.toFixed(2)} m/s (same for both at P)`,
      color: '#06d6a0',
    })
  }

  // ---- labels
  if (overlays.labels) {
    labels.push({ x: SX(0), y: SY(g1.ra) - 10, text: `Gear 1   z = ${g1.z}   x = ${g1.x.toFixed(2)}`, color: '#9fb6cf', size: 12 })
    labels.push({ x: SX(a), y: SY(g2.ra) - 10, text: `Gear 2   z = ${g2.z}   x = ${g2.x.toFixed(2)}`, color: '#9fb6cf', size: 12 })
    labels.push({ x: SX(a / 2), y: SY(0) + 18, text: `a = ${a.toFixed(2)} mm`, color: '#7d93ab', size: 11.5 })
    labels.push({ x: SX(mesh.P.x) + 10, y: SY(mesh.P.y) + 16, text: 'P', color: '#e6edf5', size: 11 })
  }

  ctx.setTransform(dpr, 0, 0, dpr, 0, 0)
  ctx.textAlign = 'center'
  for (const l of labels) {
    ctx.font = `${l.size ?? 11.5}px ui-monospace, Consolas, monospace`
    ctx.fillStyle = l.color ?? '#9fb6cf'
    ctx.fillText(l.text, l.x, l.y)
  }

  // ---- scale bar: absolute size reference (view auto-fits, so size is otherwise hidden)
  if (overlays.labels) {
    const barMm = niceStep(120 / cam.s)
    const barPx = barMm * cam.s
    const x0 = 16, y0 = H - 66
    ctx.strokeStyle = '#9fb6cf'
    ctx.lineWidth = 1.5
    ctx.beginPath()
    ctx.moveTo(x0, y0); ctx.lineTo(x0 + barPx, y0)
    ctx.moveTo(x0, y0 - 5); ctx.lineTo(x0, y0 + 5)
    ctx.moveTo(x0 + barPx, y0 - 5); ctx.lineTo(x0 + barPx, y0 + 5)
    ctx.stroke()
    ctx.font = '11.5px ui-monospace, Consolas, monospace'
    ctx.fillStyle = '#9fb6cf'
    ctx.textAlign = 'left'
    ctx.fillText(`${+barMm.toFixed(2)} mm`, x0, y0 - 9)
  }
}

export default function GearCanvas({ g1, g2, mesh, n1, dir, running, overlays, setOverlays, setRunning, setN1, setDir }) {
  const canvasRef = useRef(null)
  // Latest speed, so several wheel events before a re-render each step from the last one
  const n1Ref = useRef(n1)
  n1Ref.current = n1
  const camRef = useRef({ s: 8, cx: mesh.a / 2, cy: 0 })
  const th1Ref = useRef(mesh.theta1_0)
  const trailRef = useRef([])
  const frameRef = useRef({ g1, g2, mesh, overlays, n1, dir, running })
  frameRef.current = { g1, g2, mesh, overlays, n1, dir, running }

  const path1 = useMemo(() => gearPath(g1), [g1])
  const path2 = useMemo(() => gearPath(g2), [g2])
  const pathsRef = useRef({ path1, path2 })
  pathsRef.current = { path1, path2 }

  const fitView = () => {
    const cv = canvasRef.current
    if (!cv) return
    const W = cv.clientWidth, H = cv.clientHeight
    if (!W || !H) return
    const f = frameRef.current
    const pad = 3 * f.g1.m
    const s = Math.min(
      (0.9 * W) / (f.g1.ra + f.mesh.a + f.g2.ra + pad),
      (0.82 * H) / (2 * Math.max(f.g1.ra, f.g2.ra) + pad)
    )
    camRef.current = { s, cx: f.mesh.a / 2, cy: 0 }
  }

  // Reset kinematics when the mesh (phase) changes
  useEffect(() => {
    th1Ref.current = mesh.theta1_0
    trailRef.current = []
  }, [mesh])

  // Fit once on mount; later parameter changes keep the current zoom (use Fit or double-click)
  useEffect(() => {
    fitView()
  }, [])

  // Render loop
  useEffect(() => {
    let raf = 0
    let last = performance.now()
    const loop = (now) => {
      const dt = clamp((now - last) / 1000, 0, 0.05)
      last = now
      const f = frameRef.current
      if (f.running) th1Ref.current += f.dir * ((2 * Math.PI * f.n1) / 60) * dt
      const cv = canvasRef.current
      if (cv) {
        drawFrame(cv, camRef.current, th1Ref.current, theta2Of(th1Ref.current, f.mesh), f, pathsRef.current.path1, pathsRef.current.path2, trailRef.current)
      }
      raf = requestAnimationFrame(loop)
    }
    raf = requestAnimationFrame(loop)
    return () => cancelAnimationFrame(raf)
  }, [])

  // Camera interaction
  useEffect(() => {
    const cv = canvasRef.current
    if (!cv) return
    let drag = null
    const onDown = (e) => {
      drag = { x: e.clientX, y: e.clientY }
      cv.setPointerCapture(e.pointerId)
    }
    const onMove = (e) => {
      if (!drag) return
      const cam = camRef.current
      cam.cx -= (e.clientX - drag.x) / cam.s
      cam.cy += (e.clientY - drag.y) / cam.s
      drag = { x: e.clientX, y: e.clientY }
    }
    const onUp = () => { drag = null }
    const onWheel = (e) => {
      e.preventDefault()
      const cam = camRef.current
      const rect = cv.getBoundingClientRect()
      const mx = e.clientX - rect.left, my = e.clientY - rect.top
      const wx = cam.cx + (mx - rect.width / 2) / cam.s
      const wy = cam.cy - (my - rect.height / 2) / cam.s
      cam.s = clamp(cam.s * Math.exp(-e.deltaY * 0.0014), 0.3, 400)
      cam.cx = wx - (mx - rect.width / 2) / cam.s
      cam.cy = wy + (my - rect.height / 2) / cam.s
    }
    const onDbl = () => fitView()
    cv.addEventListener('pointerdown', onDown)
    cv.addEventListener('pointermove', onMove)
    cv.addEventListener('pointerup', onUp)
    cv.addEventListener('pointercancel', onUp)
    cv.addEventListener('wheel', onWheel, { passive: false })
    cv.addEventListener('dblclick', onDbl)
    return () => {
      cv.removeEventListener('pointerdown', onDown)
      cv.removeEventListener('pointermove', onMove)
      cv.removeEventListener('pointerup', onUp)
      cv.removeEventListener('pointercancel', onUp)
      cv.removeEventListener('wheel', onWheel)
      cv.removeEventListener('dblclick', onDbl)
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  const n2 = (-n1 * g1.z) / g2.z
  const v = ((2 * Math.PI * n1) / 60) * mesh.r1w / 1000
  const fm = (n1 * g1.z) / 60

  return (
    <div className="gs-stage">
      <canvas ref={canvasRef} className="gs-canvas" />
      <div className="gs-toolbar">
        <button className={'gs-tb' + (running ? '' : ' gs-tb-primary')} onClick={() => setRunning(!running)}>
          {running ? '❚❚ Pause' : '▶ Run'}
        </button>
        <span
          className="gs-rpm"
          onWheel={(e) => {
            if (e.deltaY === 0) return
            const next = Math.max(0.5, bandWheel(n1Ref.current, e.deltaY < 0 ? 1 : -1, SPEED_BANDS))
            n1Ref.current = next
            setN1(next)
          }}
        >
          <input
            type="range" min={0.5} max={300} step={0.5} value={n1}
            onChange={(e) => setN1(Number(e.target.value))}
          />
          <span className="gs-rpmval">{n1} rpm</span>
        </span>
        <button className="gs-tb" onClick={() => setDir(dir === 1 ? -1 : 1)}>
          {dir === 1 ? '⟲ CCW' : '⟳ CW'}
        </button>
        <button className="gs-tb" onClick={fitView}>⤢ Fit</button>
        <span className="gs-sep" />
        <span className="gs-chips">
          {CHIPS.map(([k, name, color]) => (
            <button
              key={k}
              className={'gs-chip' + (overlays[k] ? ' gs-on' : '')}
              onClick={() => setOverlays({ ...overlays, [k]: !overlays[k] })}
            >
              <i style={{ background: color }} />
              {name}
            </button>
          ))}
        </span>
      </div>
      <div className="gs-status">
        <span>n₁ <b>{n1.toFixed(0)} rpm {dir === 1 ? 'CCW' : 'CW'}</b></span>
        <span>n₂ <b>{n2.toFixed(1)} rpm</b></span>
        <span>i <b>{mesh.ratio.toFixed(3)}</b></span>
        <span>v <b>{v.toFixed(2)} m/s</b></span>
        <span>f<sub>mesh</sub> <b>{fm.toFixed(1)} Hz</b></span>
        <span>ε<sub>α</sub> <b>{mesh.contactRatio.toFixed(2)}</b></span>
        <span>m <b>{g1.m.toFixed(2)} mm</b></span>
        <span>a <b>{mesh.a.toFixed(2)} mm</b></span>
        {mesh.interference && <span className="gs-bad">⚠ interference</span>}
      </div>
    </div>
  )
}
