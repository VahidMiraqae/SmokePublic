import { flankHalfAngle } from './gear.js'
import { inv, solveInv } from './involute.js'

// Mesh geometry for two external spur gears sharing module and pressure angle.
// World frame: gear 1 center at origin, gear 2 center at (a, 0).
//   aStd:         standard (zero-backlash) center distance
//   a:            actual center distance
//   alphaW:       operating pressure angle (rad)
//   r1w, r2w:     operating pitch radii
//   P:            pitch point (gear 1 at origin, gear 2 at (a, 0))
//   laDir:        unit direction of the upper line of action (through P)
//   laT0, laT1:   active line-of-action segment (t along laDir from P)
//   contactRatio: transverse contact ratio
//   backlash:     normal backlash at operating pitch circle (mm)
//   ratio:        i = z2 / z1
//   theta1_0, theta2_0: base rotation phases (rad)
//   interference: true when a is below the standard center distance
export function computeMesh(g1, g2, aUser) {
  const { z: z1, m, alpha, x: x1 } = g1
  const { z: z2, x: x2 } = g2
  const rb1 = g1.rb
  const rb2 = g2.rb

  // Zero-backlash operating pressure angle and standard center distance
  const alphaWstd = solveInv(inv(alpha) + (2 * (x1 + x2) * Math.tan(alpha)) / (z1 + z2), Math.min(1.1, alpha + 0.05))
  const aStd = (rb1 + rb2) / Math.cos(alphaWstd)
  const a = aUser ?? aStd

  // cos(alphaW) = (rb1 + rb2) / a  (line of action is the common tangent through P)
  const alphaW = Math.acos(Math.max(0, Math.min(1, (rb1 + rb2) / a)))
  const r1w = (a * rb1) / (rb1 + rb2)
  const r2w = (a * rb2) / (rb1 + rb2)
  const P = { x: r1w, y: 0 }
  const laDir = { x: -Math.sin(alphaW), y: Math.cos(alphaW) }

  const s1 = Math.sqrt(Math.max(0, g1.ra * g1.ra - rb1 * rb1))
  const s2 = Math.sqrt(Math.max(0, g2.ra * g2.ra - rb2 * rb2))
  const laT0 = r1w * Math.sin(alphaW) - s1 // gear-1 tip end (toward gear 2)
  const laT1 = s2 - r2w * Math.sin(alphaW) // gear-2 tip end (toward gear 1)
  const pb = Math.PI * m * Math.cos(alpha) // base pitch
  const contactRatio = (laT1 - laT0) / pb

  // Backlash at the operating pitch circle (normal, along the line of action)
  const halfTooth1 = flankHalfAngle(rb1, g1.C, r1w)
  const halfGap2 = Math.PI / z2 - flankHalfAngle(rb2, g2.C, r2w)
  const backlash = 2 * (halfGap2 * r2w - halfTooth1 * r1w) * Math.cos(alphaW)

  const ratio = z2 / z1

  // Meshing phase: gear-1 tooth 0's ccw flank and the facing gap flank of gear 2
  // both pass through the pitch point (zero-backlash contact position).
  // Gear 1 tooth 0 centred at -h1 so its ccw flank passes P (angle 0);
  // gear 2 tooth 0 centred at pi - h2 so its ccw flank passes P (angle pi).
  const theta1_0 = -halfTooth1
  const theta2_0 = Math.PI - flankHalfAngle(rb2, g2.C, r2w)

  const interference = a < aStd - 1e-9
  return { g1, g2, aStd, a, alphaW, r1w, r2w, P, laDir, laT0, laT1, contactRatio, backlash, ratio, theta1_0, theta2_0, interference }
}

// Rotation of gear 2 given gear 1 rotation (base phases from the mesh).
export function theta2Of(th1, mesh) {
  return mesh.theta2_0 - (mesh.g1.z / mesh.g2.z) * (th1 - mesh.theta1_0)
}

// ---------------------------------------------------------------------------
// Contact point: closest approach of the two outlines in the meshing window.
// ---------------------------------------------------------------------------

const clamp01 = (v) => Math.min(1, Math.max(0, v))

// Closest points between segments (x1,y1)-(x2,y2) and (x3,y3)-(x4,y4).
// Returns the midpoint of the closest pair and their distance d.
function segSeg(x1, y1, x2, y2, x3, y3, x4, y4) {
  const d1x = x2 - x1, d1y = y2 - y1
  const d2x = x4 - x3, d2y = y4 - y3
  const wx = x1 - x3, wy = y1 - y3
  const a = d1x * d1x + d1y * d1y
  const e = d2x * d2x + d2y * d2y
  const b1 = d1x * wx + d1y * wy
  const b2 = d2x * wx + d2y * wy
  const c = d1x * d2x + d1y * d2y
  const EPS = 1e-14
  let s = 0, t = 0
  if (a < EPS && e < EPS) {
    s = 0; t = 0
  } else if (a < EPS) {
    s = 0; t = clamp01(b2 / e)
  } else if (e < EPS) {
    s = clamp01(-b1 / a); t = 0
  } else {
    const det = a * e - c * c
    if (det < EPS) {
      s = 0; t = clamp01(b2 / e)
    } else {
      s = (-b1 * e + c * b2) / det
      t = (a * b2 - c * b1) / det
      if (s < 0) { s = 0; t = clamp01(b2 / e) }
      else if (s > 1) { s = 1; t = clamp01((b2 + c) / e) }
      else if (t < 0) { t = 0; s = clamp01(-b1 / a) }
      else if (t > 1) { t = 1; s = clamp01((c - b1) / a) }
    }
  }
  const px = x1 + s * d1x, py = y1 + s * d1y
  const qx = x3 + t * d2x, qy = y3 + t * d2y
  const dx = px - qx, dy = py - qy
  return { x: (px + qx) / 2, y: (py + qy) / 2, d: Math.sqrt(dx * dx + dy * dy) }
}

function worldPoint(p, c, s, ox, oy) {
  return [ox + p.x * c - p.y * s, oy + p.x * s + p.y * c]
}

// Closest approach between the two gear outlines near the pitch point.
// `gap` ~ 0 means the flanks are in contact.
export function findContact(mesh, th1, th2) {
  const { g1, g2, P, a } = mesh
  const R = Math.max(Math.abs(mesh.laT0), Math.abs(mesh.laT1)) + g1.m
  const R2 = R * R
  const n1 = g1.outline.length
  const n2 = g2.outline.length
  const c1 = Math.cos(th1), s1 = Math.sin(th1)
  const c2 = Math.cos(th2), s2 = Math.sin(th2)

  const wx1 = [], wy1 = [], ix1 = []
  for (let i = 0; i < n1; i++) {
    const p = g1.outline[i]
    const x = p.x * c1 - p.y * s1
    const y = p.x * s1 + p.y * c1
    const dx = x - P.x, dy = y - P.y
    if (dx * dx + dy * dy < R2) { wx1.push(x); wy1.push(y); ix1.push(i) }
  }
  const wx2 = [], wy2 = [], ix2 = []
  for (let i = 0; i < n2; i++) {
    const p = g2.outline[i]
    const x = a + p.x * c2 - p.y * s2
    const y = p.x * s2 + p.y * c2
    const dx = x - P.x, dy = y - P.y
    if (dx * dx + dy * dy < R2) { wx2.push(x); wy2.push(y); ix2.push(i) }
  }
  if (wx1.length < 2 || wx2.length < 2) return null

  // Cap the pair count for very high tooth counts
  let stride1 = 1, stride2 = 1
  const count = () => Math.ceil(wx1.length / stride1) * Math.ceil(wx2.length / stride2)
  while (count() > 250000) {
    if (wx2.length >= wx1.length) stride2 *= 2; else stride1 *= 2
  }

  let best = Infinity, bi = 0, bj = 0
  for (let i = 0; i < wx1.length; i += stride1) {
    const x = wx1[i], y = wy1[i]
    for (let j = 0; j < wx2.length; j += stride2) {
      const dx = x - wx2[j], dy = y - wy2[j]
      const d2 = dx * dx + dy * dy
      if (d2 < best) { best = d2; bi = i; bj = j }
    }
  }

  // Exact segment-level refinement around the best coarse pair
  let bx = 0, by = 0, bg = Infinity
  const segs1 = [ix1[bi], (ix1[bi] - 1 + n1) % n1]
  const segs2 = [ix2[bj], (ix2[bj] - 1 + n2) % n2]
  for (const si of segs1) {
    for (const sj of segs2) {
      const [ax, ay] = worldPoint(g1.outline[si], c1, s1, 0, 0)
      const [bxx, byy] = worldPoint(g1.outline[(si + 1) % n1], c1, s1, 0, 0)
      const [cx, cy] = worldPoint(g2.outline[sj], c2, s2, a, 0)
      const [dx2, dy2] = worldPoint(g2.outline[(sj + 1) % n2], c2, s2, a, 0)
      const r = segSeg(ax, ay, bxx, byy, cx, cy, dx2, dy2)
      if (r.d < bg) { bg = r.d; bx = r.x; by = r.y }
    }
  }
  return { x: bx, y: by, gap: bg }
}
