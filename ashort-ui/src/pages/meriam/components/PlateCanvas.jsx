import { useEffect, useRef } from 'react'

// Static 2-D mechanics figure on canvas: plate outlines with holes/notches, or a
// general scene (beam, block on an incline, cable, ...). The problem supplies a
// plain data block:
//   {
//     width, height,
//     view: { xMin, xMax, yMin, yMax },
//     axes: true,                    // optional, default true
//     solids:  [ { type: 'polygon', points: [[x, y], ...], fill: true } ],
//     cutouts: [ { type: 'circle', cx, cy, r },
//                { type: 'notch', cx, cy, r } ],  // semicircle below (cx, cy)
//     lines:   [ { from: [x, y], to: [x, y], dashed: false, width: 2, color } ],
//     arrows:  [ { from: [x, y], to: [x, y], label, color, dashed } ],
//     dots:    [ { x, y, r, label, color } ],
//     labels:  [ { text, x, y } ],
//   }
// Coordinates are in figure units (mm or m for these problems).
export default function PlateCanvas({
  width = 620,
  height = 460,
  view = { xMin: 0, xMax: 1, yMin: 0, yMax: 1 },
  axes = true,
  solids = [],
  cutouts = [],
  lines = [],
  arrows = [],
  dots = [],
  labels = [],
  shapes = [],
  circles = [],
  supports = [],
  ground = [],
  springs = [],
  dims = [],
  arcs = [],
}) {
  const ref = useRef(null)

  useEffect(() => {
    const canvas = ref.current
    if (!canvas) return
    const dpr = window.devicePixelRatio || 1
    canvas.width = width * dpr
    canvas.height = height * dpr
    const ctx = canvas.getContext('2d')
    ctx.scale(dpr, dpr)
    drawScene(ctx, width, height, { view, axes, solids, cutouts, lines, arrows, dots, labels, shapes, circles, supports, ground, springs, dims, arcs })
  }, [width, height, view, axes, solids, cutouts, lines, arrows, dots, labels, shapes, circles, supports, ground, springs, dims, arcs])

  return (
    <canvas
      ref={ref}
      className='vector-canvas'
      style={{ width: '100%', maxWidth: width, aspectRatio: width + ' / ' + height }}
      aria-label='Mechanics diagram'
    />
  )
}

function makeTransform(W, H, view) {
  const pad = 44
  const spanX = view.xMax - view.xMin
  const spanY = view.yMax - view.yMin
  const s = Math.min((W - 2 * pad) / spanX, (H - 2 * pad) / spanY)
  const ox = (W - spanX * s) / 2
  const oy = (H - spanY * s) / 2 + spanY * s
  return {
    s,
    toX: (x) => ox + (x - view.xMin) * s,
    toY: (y) => oy - (y - view.yMin) * s,
  }
}

function drawScene(ctx, W, H, d) {
  ctx.clearRect(0, 0, W, H)
  const t = makeTransform(W, H, d.view)

  if (d.axes) drawAxes(ctx, t, d.view)

  // Solid material: one fill path so shared edges between pieces do not show.
  const filled = d.solids.filter((sh) => sh.fill !== false)
  ctx.save()
  ctx.beginPath()
  for (const sh of filled) addPolygon(ctx, t, sh.points)
  ctx.fillStyle = '#cbd5e1'
  ctx.fill()

  // Remove cutouts from the filled area.
  if (d.cutouts.length) {
    ctx.globalCompositeOperation = 'destination-out'
    ctx.beginPath()
    for (const c of d.cutouts) addCutout(ctx, t, c)
    ctx.fill()
  }
  ctx.restore()

  // Outlines on top.
  ctx.save()
  ctx.strokeStyle = '#334155'
  ctx.lineWidth = 2
  ctx.lineJoin = 'round'
  for (const sh of d.solids) {
    ctx.beginPath()
    addPolygon(ctx, t, sh.points)
    ctx.stroke()
  }
  ctx.strokeStyle = '#64748b'
  ctx.lineWidth = 1.5
  for (const c of d.cutouts) {
    ctx.beginPath()
    addCutout(ctx, t, c)
    ctx.stroke()
  }
  ctx.restore()

  drawExtras(ctx, t, d)

  // Plain lines (members, ground, cables).
  ctx.save()
  ctx.lineCap = 'round'
  for (const ln of d.lines) {
    ctx.save()
    ctx.setLineDash(ln.dashed ? [6, 5] : [])
    ctx.strokeStyle = ln.color || '#0f172a'
    ctx.lineWidth = ln.width || 2
    line(ctx, t.toX(ln.from[0]), t.toY(ln.from[1]), t.toX(ln.to[0]), t.toY(ln.to[1]))
    ctx.restore()
  }
  ctx.restore()

  // Force arrows.
  for (const ar of d.arrows) drawArrow(ctx, t, ar)

  // Joint / point markers.
  ctx.save()
  for (const p of d.dots) {
    const px = t.toX(p.x)
    const py = t.toY(p.y)
    ctx.beginPath()
    ctx.arc(px, py, p.r || 4, 0, Math.PI * 2)
    ctx.fillStyle = p.color || '#0f172a'
    ctx.fill()
    if (p.label) {
      ctx.fillStyle = '#0f172a'
      ctx.font = 'bold 13px ui-sans-serif, system-ui, sans-serif'
      ctx.textAlign = 'center'
      ctx.textBaseline = 'middle'
      ctx.fillText(p.label, px + 12, py - 12)
    }
  }
  ctx.restore()

  // Annotations.
  ctx.save()
  ctx.fillStyle = '#0f172a'
  ctx.font = '13px ui-sans-serif, system-ui, sans-serif'
  ctx.textAlign = 'center'
  ctx.textBaseline = 'middle'
  for (const l of d.labels) {
    ctx.fillStyle = l.color || '#0f172a'
    ctx.font = (l.bold ? 'bold ' : '') + (l.size || 13) + 'px ui-sans-serif, system-ui, sans-serif'
    ctx.textAlign = l.align || 'center'
    ctx.fillText(l.text, t.toX(l.x), t.toY(l.y))
  }
  ctx.restore()
}

function addPolygon(ctx, t, points) {
  points.forEach(([x, y], i) => {
    const px = t.toX(x)
    const py = t.toY(y)
    if (i === 0) ctx.moveTo(px, py)
    else ctx.lineTo(px, py)
  })
  ctx.closePath()
}

function addCutout(ctx, t, c) {
  const px = t.toX(c.cx)
  const py = t.toY(c.cy)
  const r = c.r * t.s
  if (c.type === 'circle') {
    ctx.moveTo(px + r, py)
    ctx.arc(px, py, r, 0, Math.PI * 2)
    return
  }
  // 'notch': semicircle hanging below the point (cx, cy) on the top edge.
  ctx.moveTo(px + r, py)
  ctx.arc(px, py, r, 0, Math.PI)
  ctx.closePath()
}

function drawArrow(ctx, t, ar) {
  const x1 = t.toX(ar.from[0])
  const y1 = t.toY(ar.from[1])
  const x2 = t.toX(ar.to[0])
  const y2 = t.toY(ar.to[1])
  const color = ar.color || '#b91c1c'
  const theta = Math.atan2(y2 - y1, x2 - x1)

  ctx.save()
  ctx.strokeStyle = color
  ctx.fillStyle = color
  ctx.lineWidth = 2.5
  ctx.lineCap = 'round'
  ctx.setLineDash(ar.dashed ? [6, 5] : [])
  line(ctx, x1, y1, x2, y2)
  ctx.setLineDash([])
  arrow(ctx, x2, y2, theta)
  ctx.restore()

  if (ar.label) {
    ctx.save()
    ctx.fillStyle = color
    ctx.font = 'bold 13px ui-sans-serif, system-ui, sans-serif'
    ctx.textAlign = 'center'
    ctx.textBaseline = 'middle'
    ctx.fillText(
      ar.label,
      (x1 + x2) / 2 + 10 * Math.cos(theta + Math.PI / 2),
      (y1 + y2) / 2 + 10 * Math.sin(theta + Math.PI / 2)
    )
    ctx.restore()
  }
}

function drawAxes(ctx, t, view) {
  ctx.save()
  ctx.strokeStyle = '#94a3b8'
  ctx.fillStyle = '#64748b'
  ctx.lineWidth = 1.5
  ctx.font = '13px ui-sans-serif, system-ui, sans-serif'

  const x0 = t.toX(0)
  const y0 = t.toY(0)

  line(ctx, t.toX(view.xMin), y0, t.toX(view.xMax), y0)
  arrow(ctx, t.toX(view.xMax), y0, 0)
  ctx.textAlign = 'left'
  ctx.textBaseline = 'middle'
  ctx.fillText('x', t.toX(view.xMax) + 6, y0)

  line(ctx, x0, t.toY(view.yMin), x0, t.toY(view.yMax))
  arrow(ctx, x0, t.toY(view.yMax), -Math.PI / 2)
  ctx.fillText('y', x0 + 6, t.toY(view.yMax))

  ctx.beginPath()
  ctx.arc(x0, y0, 2.5, 0, Math.PI * 2)
  ctx.fill()
  ctx.restore()
}

function line(ctx, x1, y1, x2, y2) {
  ctx.beginPath()
  ctx.moveTo(x1, y1)
  ctx.lineTo(x2, y2)
  ctx.stroke()
}

function arrow(ctx, x, y, angle) {
  const s = 9
  ctx.beginPath()
  ctx.moveTo(x, y)
  ctx.lineTo(x - s * Math.cos(angle - 0.4), y - s * Math.sin(angle - 0.4))
  ctx.lineTo(x - s * Math.cos(angle + 0.4), y - s * Math.sin(angle + 0.4))
  ctx.closePath()
  ctx.fill()
}

// ---- Extended primitives (see AGENTS.md "Diagram framework") ----
const FONT = 'ui-sans-serif, system-ui, sans-serif'

function drawExtras(ctx, t, d) {
  // Ground: hatched surface line.
  for (const g of d.ground) drawGround(ctx, t, g)
  // Free-standing filled shapes (blocks, weights, wedges) and circles (pulleys, drums).
  for (const sh of d.shapes) {
    ctx.save()
    ctx.beginPath()
    addPolygon(ctx, t, sh.points)
    ctx.fillStyle = sh.fill || '#e2e8f0'
    ctx.fill()
    ctx.strokeStyle = sh.stroke || '#334155'
    ctx.lineWidth = sh.width || 2
    ctx.lineJoin = 'round'
    ctx.stroke()
    ctx.restore()
  }
  for (const c of d.circles) {
    ctx.save()
    ctx.beginPath()
    ctx.arc(t.toX(c.cx), t.toY(c.cy), c.r * t.s, 0, Math.PI * 2)
    if (c.fill !== null) {
      ctx.fillStyle = c.fill || '#e2e8f0'
      ctx.fill()
    }
    ctx.strokeStyle = c.stroke || '#334155'
    ctx.lineWidth = c.width || 2
    ctx.stroke()
    ctx.restore()
  }
  for (const sp of d.springs) drawSpring(ctx, t, sp)
  for (const dm of d.dims) drawDim(ctx, t, dm)
  for (const a of d.arcs) drawArc(ctx, t, a)
  for (const s of d.supports) drawSupport(ctx, t, s)
}

function drawGround(ctx, t, g) {
  const x1 = t.toX(g.from[0]), y1 = t.toY(g.from[1])
  const x2 = t.toX(g.to[0]), y2 = t.toY(g.to[1])
  const len = Math.hypot(x2 - x1, y2 - y1)
  const ux = (x2 - x1) / len, uy = (y2 - y1) / len
  // hatch side: below the line when going left-to-right (screen normal)
  const side = g.side === 'above' ? -1 : 1
  const nx = -uy * side, ny = ux * side
  ctx.save()
  ctx.strokeStyle = '#475569'
  ctx.lineWidth = 2
  line(ctx, x1, y1, x2, y2)
  ctx.lineWidth = 1
  for (let k = 8; k < len; k += 9) {
    const bx = x1 + ux * k, by = y1 + uy * k
    line(ctx, bx, by, bx + nx * 9 - ux * 7, by + ny * 9 - uy * 7)
  }
  ctx.restore()
}

function drawSpring(ctx, t, sp) {
  const x1 = t.toX(sp.from[0]), y1 = t.toY(sp.from[1])
  const x2 = t.toX(sp.to[0]), y2 = t.toY(sp.to[1])
  const len = Math.hypot(x2 - x1, y2 - y1)
  const ux = (x2 - x1) / len, uy = (y2 - y1) / len
  const n = sp.coils || 7, lead = Math.min(14, len * 0.15), amp = sp.amp || 8
  ctx.save()
  ctx.strokeStyle = sp.color || '#7c3aed'
  ctx.lineWidth = 2
  ctx.lineJoin = 'round'
  ctx.beginPath()
  ctx.moveTo(x1, y1)
  ctx.lineTo(x1 + ux * lead, y1 + uy * lead)
  const body = len - 2 * lead
  for (let i = 0; i < n * 2; i++) {
    const f = (i + 0.5) / (n * 2)
    const sgn = i % 2 === 0 ? 1 : -1
    ctx.lineTo(x1 + ux * (lead + body * f) - uy * amp * sgn, y1 + uy * (lead + body * f) + ux * amp * sgn)
  }
  ctx.lineTo(x2 - ux * lead, y2 - uy * lead)
  ctx.lineTo(x2, y2)
  ctx.stroke()
  ctx.restore()
  if (sp.label) text(ctx, sp.label, (x1 + x2) / 2 - uy * 22, (y1 + y2) / 2 + ux * 22, sp.color || '#7c3aed', true)
}

function drawDim(ctx, t, dm) {
  // Dimension line with end ticks and text, offset perpendicular by dm.offset (figure units).
  const off = (dm.offset || 0) * t.s
  const x1 = t.toX(dm.from[0]), y1 = t.toY(dm.from[1])
  const x2 = t.toX(dm.to[0]), y2 = t.toY(dm.to[1])
  const len = Math.hypot(x2 - x1, y2 - y1)
  const ux = (x2 - x1) / len, uy = (y2 - y1) / len
  const nx = uy, ny = -ux // left of travel direction on screen
  const ax = x1 + nx * off, ay = y1 + ny * off
  const bx = x2 + nx * off, by = y2 + ny * off
  ctx.save()
  ctx.strokeStyle = '#64748b'
  ctx.fillStyle = '#64748b'
  ctx.lineWidth = 1
  if (off) {
    line(ctx, x1, y1, ax + nx * 4 * Math.sign(off), ay + ny * 4 * Math.sign(off))
    line(ctx, x2, y2, bx + nx * 4 * Math.sign(off), by + ny * 4 * Math.sign(off))
  }
  line(ctx, ax, ay, bx, by)
  arrow(ctx, bx, by, Math.atan2(by - ay, bx - ax))
  arrow(ctx, ax, ay, Math.atan2(ay - by, ax - bx))
  ctx.restore()
  const sgn = off >= 0 ? 1 : -1
  text(ctx, dm.text, (ax + bx) / 2 + nx * 11 * sgn, (ay + by) / 2 + ny * 11 * sgn, '#334155', false)
}

function drawArc(ctx, t, a) {
  // Angle arc from fromDeg to toDeg (CCW positive, figure orientation). `moment: true` adds an arrow head.
  const cx = t.toX(a.cx), cy = t.toY(a.cy), r = a.r * t.s
  const f = (-a.fromDeg * Math.PI) / 180, e = (-a.toDeg * Math.PI) / 180
  const ccw = a.toDeg > a.fromDeg
  ctx.save()
  ctx.strokeStyle = a.color || '#475569'
  ctx.fillStyle = a.color || '#475569'
  ctx.lineWidth = a.moment ? 2.5 : 1.5
  ctx.beginPath()
  ctx.arc(cx, cy, r, f, e, ccw)
  ctx.stroke()
  if (a.moment) {
    const tang = ccw ? e - Math.PI / 2 : e + Math.PI / 2
    arrow(ctx, cx + r * Math.cos(e), cy + r * Math.sin(e), tang)
  }
  ctx.restore()
  if (a.label) {
    const mid = (f + e) / 2
    text(ctx, a.label, cx + (r + 14) * Math.cos(mid), cy + (r + 14) * Math.sin(mid), a.color || '#334155', false)
  }
}

function drawSupport(ctx, t, s) {
  const x = t.toX(s.x), y = t.toY(s.y)
  ctx.save()
  ctx.translate(x, y)
  ctx.rotate((-(s.angleDeg || 0) * Math.PI) / 180)
  ctx.strokeStyle = '#334155'
  ctx.fillStyle = '#e2e8f0'
  ctx.lineWidth = 2
  if (s.type === 'fixed') {
    ctx.beginPath()
    ctx.moveTo(0, -26); ctx.lineTo(0, 26)
    ctx.stroke()
    ctx.lineWidth = 1
    for (let k = -22; k <= 22; k += 9) line(ctx, 0, k, 9, k + 8)
  } else {
    ctx.beginPath()
    ctx.moveTo(0, 0); ctx.lineTo(-12, 20); ctx.lineTo(12, 20); ctx.closePath()
    ctx.fill(); ctx.stroke()
    if (s.type === 'roller') {
      for (const dx of [-6, 6]) {
        ctx.beginPath(); ctx.arc(dx, 25, 4, 0, Math.PI * 2); ctx.fill(); ctx.stroke()
      }
      line(ctx, -16, 30, 16, 30)
    } else {
      line(ctx, -16, 20, 16, 20)
      ctx.lineWidth = 1
      for (let k = -14; k <= 14; k += 7) line(ctx, k, 20, k - 6, 27)
    }
  }
  ctx.restore()
}

function text(ctx, str, x, y, color, bold) {
  ctx.save()
  ctx.fillStyle = color
  ctx.font = (bold ? 'bold ' : '') + '13px ' + FONT
  ctx.textAlign = 'center'
  ctx.textBaseline = 'middle'
  ctx.fillText(str, x, y)
  ctx.restore()
}
