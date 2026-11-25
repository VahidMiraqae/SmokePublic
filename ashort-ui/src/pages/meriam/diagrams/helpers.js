// Geometry helpers for building <PlateCanvas/> scene data. Pure functions, ASCII only.
// All coordinates are figure units; angles are degrees CCW from +x.
const D = Math.PI / 180

export const pol = (cx, cy, r, deg) => [cx + r * Math.cos(deg * D), cy + r * Math.sin(deg * D)]

// Polygon points of a rectangle with lower-left corner (x, y).
export const rect = (x, y, w, h) => [[x, y], [x + w, y], [x + w, y + h], [x, y + h]]

// Points along a circular arc from deg a to deg b (inclusive).
export function arcPts(cx, cy, r, a, b, n = 36) {
  const pts = []
  for (let i = 0; i <= n; i++) pts.push(pol(cx, cy, r, a + ((b - a) * i) / n))
  return pts
}

// Consecutive segments as `lines` entries.
export const polyline = (pts, opts = {}) => pts.slice(1).map((p, i) => ({ from: pts[i], to: p, ...opts }))

// A force arrow ending at `to`, starting `len` away in the direction (deg) it points FROM.
export const arrowTo = (to, deg, len, label, color) => ({
  from: pol(to[0], to[1], len, deg + 180),
  to,
  label,
  color,
})

// A force arrow starting at `from`, pointing in direction `deg`, length `len`.
export const arrowFrom = (from, deg, len, label, color) => ({
  from,
  to: pol(from[0], from[1], len, deg),
  label,
  color,
})

// Block resting on an incline that rises to the right from the origin at `angleDeg`.
// Returns { pts, center, u, n } where `s` is the distance along the slope to the block's lower edge.
export function blockOnIncline(angleDeg, s, w, h) {
  const u = [Math.cos(angleDeg * D), Math.sin(angleDeg * D)]
  const n = [-u[1], u[0]]
  const p0 = [s * u[0], s * u[1]]
  const at = (a, b) => [p0[0] + a * u[0] + b * n[0], p0[1] + a * u[1] + b * n[1]]
  return { pts: [at(0, 0), at(w, 0), at(w, h), at(0, h)], center: at(w / 2, h / 2), u, n }
}

// Rectangle with a semicircular cap on top: half-width hw, rectangle height h, cap radius r (centred).
export const rectWithCap = (hw, h, r) => [[-hw, 0], [hw, 0], [hw, h], ...arcPts(0, h, r, 0, 180).slice(1, -1), [-hw, h]]

// Plot of y = fn(t) for t in [0, tMax] as `lines` plus a marker `dots` entry at tNow.
// Box: lower-left (x0, yc - half), width w; the curve is centred on yc and scaled by `scale`
// (figure units per unit of fn). Also returns axis lines (time axis at yc).
export function tracePlot(fn, tMax, tNow, { x0, yc, w, scale = 1, color = '#2563eb', n = 120 }) {
  const P = (t) => [x0 + (w * t) / tMax, yc + scale * fn(t)]
  const pts = Array.from({ length: n + 1 }, (_, i) => P((tMax * i) / n))
  const now = P(tNow)
  return {
    lines: [
      { from: [x0, yc], to: [x0 + w, yc], width: 1, color: '#94a3b8', dashed: true },
      ...pts.slice(1).map((p, i) => ({ from: pts[i], to: p, width: 2, color })),
      { from: [now[0], yc], to: now, width: 1, color: '#94a3b8', dashed: true },
    ],
    dots: [{ x: now[0], y: now[1], r: 5, color }],
  }
}
