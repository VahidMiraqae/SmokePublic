import { useEffect, useRef } from 'react'

// Draws a 2-D force diagram on canvas: x/y axes plus one or more force
// vectors, each with a magnitude label and (optionally) an angle arc.
// Angles are in degrees, measured counterclockwise from the +x axis.
export default function VectorCanvas({ forces = [], width = 560, height = 440 }) {
  const ref = useRef(null)

  useEffect(() => {
    const canvas = ref.current
    if (!canvas) return
    const dpr = window.devicePixelRatio || 1
    canvas.width = width * dpr
    canvas.height = height * dpr
    const ctx = canvas.getContext('2d')
    ctx.scale(dpr, dpr)
    drawScene(ctx, width, height, forces)
  }, [forces, width, height])

  return (
    <canvas
      ref={ref}
      className="vector-canvas"
      style={{ width: '100%', maxWidth: width, aspectRatio: `${width} / ${height}` }}
      aria-label="Force diagram"
    />
  )
}

function drawScene(ctx, W, H, forces) {
  ctx.clearRect(0, 0, W, H)
  const cx = W / 2
  const cy = H / 2

  const maxMag = Math.max(...forces.map((f) => f.magnitude), 1)
  const pxPerUnit = (0.4 * Math.min(W, H)) / maxMag
  const maxVec = maxMag * pxPerUnit
  const axisLen = Math.min(maxVec * 1.2 + 16, 0.49 * W, 0.49 * H)

  drawAxes(ctx, cx, cy, axisLen)
  for (const f of forces) drawVector(ctx, cx, cy, f, pxPerUnit)
}

function drawAxes(ctx, cx, cy, len) {
  ctx.save()
  ctx.strokeStyle = '#94a3b8'
  ctx.fillStyle = '#64748b'
  ctx.lineWidth = 1.5
  ctx.font = '14px ui-sans-serif, system-ui, sans-serif'

  // x axis
  line(ctx, cx - len, cy, cx + len, cy)
  arrow(ctx, cx + len, cy, 0)
  ctx.textAlign = 'left'
  ctx.textBaseline = 'middle'
  ctx.fillText('x', cx + len + 8, cy)

  // y axis
  line(ctx, cx, cy + len, cx, cy - len)
  arrow(ctx, cx, cy - len, -Math.PI / 2)
  ctx.fillText('y', cx + 8, cy - len - 2)

  // origin
  ctx.beginPath()
  ctx.arc(cx, cy, 2.5, 0, Math.PI * 2)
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
  const s = 10
  ctx.beginPath()
  ctx.moveTo(x, y)
  ctx.lineTo(x - s * Math.cos(angle - 0.4), y - s * Math.sin(angle - 0.4))
  ctx.lineTo(x - s * Math.cos(angle + 0.4), y - s * Math.sin(angle + 0.4))
  ctx.closePath()
  ctx.fill()
}

function drawVector(ctx, cx, cy, f, pxPerUnit) {
  const theta = (f.angleDeg * Math.PI) / 180
  const L = f.magnitude * pxPerUnit
  const x = cx + L * Math.cos(theta)
  const y = cy - L * Math.sin(theta)
  const color = f.color || '#111827'

  // angle arc + label
  if (f.showAngle) {
    const r = Math.min(34, L * 0.5)
    ctx.save()
    ctx.strokeStyle = color
    ctx.globalAlpha = 0.55
    ctx.lineWidth = 1.5
    ctx.beginPath()
    ctx.arc(cx, cy, r, 0, -theta, true)
    ctx.stroke()
    ctx.globalAlpha = 1
    const mid = theta / 2
    const lr = r + 15
    ctx.fillStyle = color
    ctx.font = '12px ui-sans-serif, system-ui, sans-serif'
    ctx.textAlign = 'center'
    ctx.textBaseline = 'middle'
    ctx.fillText(f.angleLabel || `${f.angleDeg}\u00B0`, cx + lr * Math.cos(mid), cy - lr * Math.sin(mid))
    ctx.restore()
  }

  // vector line + head
  ctx.save()
  ctx.strokeStyle = color
  ctx.fillStyle = color
  ctx.lineWidth = 2.5
  line(ctx, cx, cy, x, y)
  arrow(ctx, x, y, -theta)

  // magnitude label just beyond the tip
  const labelDist = 18
  const tx = cx + (L + labelDist) * Math.cos(theta)
  const ty = cy - (L + labelDist) * Math.sin(theta)
  ctx.font = 'bold 14px ui-sans-serif, system-ui, sans-serif'
  ctx.textAlign = 'center'
  ctx.textBaseline = 'middle'
  ctx.fillText(f.label || '', tx, ty)
  ctx.restore()
}
