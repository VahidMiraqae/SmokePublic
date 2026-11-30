import { thetaP } from './involute.js'

// Parameters of one external spur gear (units: mm, radians):
//   z:     tooth count
//   m:     module
//   alpha: pressure angle (rad)
//   x:     profile shift coefficient
//   bore:  bore diameter (drawn, informational)
//
// computeGear returns the gear geometry. `outline` is a closed CCW polygon in local
// coordinates (origin = gear center); each point is { x, y, tooth, flank } where
// flank is 0 = non-flank (root/tip), 1 = cw flank, 2 = ccw flank.

const N_FLANK = 60 // samples per flank in the default outline
const TIP_SEGMENTS = 3 // tip arc segments in the default outline
const ROOT_SEGMENTS = 5 // root arc segments in the default outline
const MAX_DEPTH = 16 // limit on tolerance-driven refinement

// Angular half thickness of the tooth at radius rho (the involute flank angle from the tooth centerline)
export function flankHalfAngle(rb, C, rho) {
  const ar = Math.acos(Math.min(1, Math.max(-1, rb / rho)))
  return C - thetaP(Math.tan(ar))
}

// Polar point (rho, ang) as {x, y}
const polar = (rho, ang) => ({ x: rho * Math.cos(ang), y: rho * Math.sin(ang) })

// Distance (mm) from point p to the segment a-b
function segmentDistance(p, a, b) {
  const dx = b.x - a.x
  const dy = b.y - a.y
  const L2 = dx * dx + dy * dy
  const t = L2 === 0 ? 0 : Math.max(0, Math.min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / L2))
  return Math.hypot(p.x - (a.x + t * dx), p.y - (a.y + t * dy))
}

// Fractions in [0, 1] at which a curve (point(f) gives its position) is sampled. Without a
// tolerance they are evenly spaced, n segments. With one, a piece is split again while its
// curve points stray from the chord by more than tol (mm), so samples gather where it bends.
function sampleFractions(point, n, tol) {
  if (!tol) return Array.from({ length: n + 1 }, (_, i) => i / n)
  const deviation = (a, b) => {
    const pa = point(a)
    const pb = point(b)
    let worst = 0
    for (const q of [0.25, 0.5, 0.75]) {
      worst = Math.max(worst, segmentDistance(point(a + (b - a) * q), pa, pb))
    }
    return worst
  }
  const out = [0]
  const split = (a, b, depth) => {
    if (depth < MAX_DEPTH && deviation(a, b) > tol) {
      const mid = (a + b) / 2
      split(a, mid, depth + 1)
      split(mid, b, depth + 1)
    } else {
      out.push(b)
    }
  }
  split(0, 1, 0)
  return out
}

// tol (mm) is the optional export resolution: the outline is then sampled so that no flank,
// tip or root piece deviates from the true curve by more than tol. Without it the outline
// keeps the fixed on-screen sampling.
export function computeGear(p, { tol } = {}) {
  const { z, m, alpha, x } = p
  const r = (m * z) / 2
  const rb = r * Math.cos(alpha)
  const ra = (m / 2) * (z + 2 + 2 * x)
  const rf = Math.max((m / 2) * (z - 2.5 + 2 * x), 0.25 * m)
  const tipBelowBase = ra <= rb
  const alphaA = tipBelowBase ? 0 : Math.acos(Math.min(1, rb / ra))
  // half tooth angle at base circle: (pi/2 + 2x tan a)/z + inv(a)
  const C = (Math.PI / 2 + 2 * x * Math.tan(alpha)) / z + thetaP(Math.tan(alpha))
  const toothThk = 2 * r * flankHalfAngle(rb, C, r)
  const tipThk = 2 * ra * flankHalfAngle(rb, C, ra)

  const outline = []
  const pt = (rho, ang, tooth, flank = 0) =>
    outline.push({ x: rho * Math.cos(ang), y: rho * Math.sin(ang), tooth, flank })

  if (!tipBelowBase) {
    const aMin = rf >= rb ? Math.acos(Math.min(1, rb / rf)) : 0
    const tMin = Math.tan(aMin)
    const tA = Math.tan(alphaA)
    // Sample positions along the flank, tip arc and root arc, as fractions of each curve.
    // They depend only on the tooth shape, so every tooth shares them.
    const flankF = sampleFractions((f) => {
      const ar = aMin + (alphaA - aMin) * f
      return polar(rb / Math.cos(ar), -C + thetaP(Math.tan(ar)))
    }, N_FLANK, tol)
    const tipF = sampleFractions((f) => {
      const t0 = -C + thetaP(tA)
      const t1 = C - thetaP(tA)
      return polar(ra, t0 + (t1 - t0) * f)
    }, TIP_SEGMENTS, tol)
    const rootF = sampleFractions((f) => {
      const rs = C - thetaP(tMin)
      const re = (2 * Math.PI) / z - C + thetaP(tMin)
      return polar(rf, rs + (re - rs) * f)
    }, ROOT_SEGMENTS, tol)
    for (let k = 0; k < z; k++) {
      const beta = (2 * Math.PI * k) / z
      // cw flank: root -> tip
      for (const f of flankF) {
        const ar = aMin + (alphaA - aMin) * f
        pt(rb / Math.cos(ar), beta - C + thetaP(Math.tan(ar)), k, 1)
      }
      // tip arc
      const t0 = beta - C + thetaP(tA)
      const t1 = beta + C - thetaP(tA)
      for (const f of tipF.slice(1, -1)) pt(ra, t0 + (t1 - t0) * f, k)
      // ccw flank: tip -> root
      for (let i = flankF.length - 1; i >= 0; i--) {
        const ar = aMin + (alphaA - aMin) * flankF[i]
        pt(rb / Math.cos(ar), beta + C - thetaP(Math.tan(ar)), k, 2)
      }
      // root corner (radial line if rf < rb) and root arc to the next tooth
      const rs = beta + C - thetaP(tMin)
      const re = beta + (2 * Math.PI) / z - C + thetaP(tMin)
      if (rf < rb) pt(rf, rs, k)
      for (const f of rootF.slice(1)) pt(rf, rs + (re - rs) * f, k)
    }
  } else {
    // degenerate: tooth tip inside base circle -> radial straight flanks
    for (let k = 0; k < z; k++) {
      const beta = (2 * Math.PI * k) / z
      const h = C
      pt(rf, beta - h, k, 1)
      pt(ra, beta - h, k, 1)
      pt(ra, beta + h, k, 2)
      pt(rf, beta + h, k, 2)
      const rs = beta + h
      const re = beta + (2 * Math.PI) / z - h
      for (let i = 1; i <= 4; i++) pt(rf, rs + ((re - rs) * i) / 4, k)
    }
  }

  return { p, z, m, alpha, x, r, rb, ra, rf, alphaA, C, toothThk, tipThk, outline, tipBelowBase }
}
