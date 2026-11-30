// Strength of materials: buckling, stress concentration, contact, fracture,
// thick cylinders, indeterminate beams, trusses and deflection by Castigliano.
// SI units throughout (m, N, Pa). Tension positive.

import { solve } from './linalg.js'
import { PI } from './statics.js'

// --- Column buckling -------------------------------------------------------------

// Effective-length factors K: fixed-free 2.0, pinned-pinned 1.0, fixed-pinned 0.7, fixed-fixed 0.5.
// r = sqrt(I/A);  slenderness = K L / r;  Cc = sqrt(2 pi^2 E / Sy).
// Euler if K L / r > Cc: Pcr = pi^2 E I / (K L)^2.
// Johnson otherwise: Pcr = A [Sy - (Sy^2 / (4 pi^2 E)) (K L / r)^2].
export function columnBuckling({ E, Sy, L, K, A, I, P = NaN }) {
  const r = Math.sqrt(I / A)
  const KL = K * L
  const slenderness = KL / r
  const Cc = Math.sqrt((2 * PI * PI * E) / Sy)
  const euler = slenderness > Cc
  const Pcr = euler
    ? (PI * PI * E * I) / (KL * KL)
    : A * (Sy - ((Sy * Sy) / (4 * PI * PI * E)) * slenderness * slenderness)
  return {
    r,
    slenderness,
    Cc,
    euler,
    method: euler ? 'Euler' : 'Johnson',
    Pcr,
    fos: P > 0 ? Pcr / P : NaN,
  }
}

// --- Stress concentration (approximations) ------------------------------------------

// Central circular hole in a finite plate under tension (approximate fit).
// Kt = 3 - 3.13 (d/w) + 3.66 (d/w)^2 - 1.53 (d/w)^3.
export function ktPlateHole({ d, w }) {
  const x = d / w
  return 3 - 3.13 * x + 3.66 * x * x - 1.53 * x * x * x
}

// Elliptical hole in an infinite plate. a is the semi-axis perpendicular to the load, b parallel to it.
// Kt = 1 + 2 a / b.
export function ktEllipse({ a, b }) {
  return 1 + (2 * a) / b
}

// Peak stress = Kt x nominal stress.
export function peakStress({ Kt, sigmaNom }) {
  return Kt * sigmaNom
}

// Notch sensitivity q in 0..1. Kf = 1 + q (Kt - 1).
export function fatigueKf({ Kt, q }) {
  return 1 + q * (Kt - 1)
}

// --- Hertz contact ---------------------------------------------------------------------

// Sphere on sphere, or sphere on flat when R2 = 0 (flat means infinite radius).
// 1/R* = 1/R1 + 1/R2;  1/E* = (1 - v1^2)/E1 + (1 - v2^2)/E2.
// a = (3 F R* / (4 E*))^(1/3);  pmax = 3 F / (2 pi a^2).
export function hertzSphere({ F, R1, R2, E1, E2, v1, v2 }) {
  const Rinv = (R1 > 0 ? 1 / R1 : 0) + (R2 > 0 ? 1 / R2 : 0)
  const Rstar = 1 / Rinv
  const Estar = 1 / ((1 - v1 * v1) / E1 + (1 - v2 * v2) / E2)
  const a = Math.cbrt((3 * F * Rstar) / (4 * Estar))
  return {
    Rstar,
    Estar,
    a,
    pmax: (3 * F) / (2 * PI * a * a),
  }
}

// Parallel cylinders of length L. b = sqrt(4 F R* / (pi L E*)); pmax = 2 F / (pi b L).
export function hertzCylinder({ F, L, R1, R2, E1, E2, v1, v2 }) {
  const Rstar = 1 / ((R1 > 0 ? 1 / R1 : 0) + (R2 > 0 ? 1 / R2 : 0))
  const Estar = 1 / ((1 - v1 * v1) / E1 + (1 - v2 * v2) / E2)
  const b = Math.sqrt((4 * F * Rstar) / (PI * L * Estar))
  return {
    Rstar,
    Estar,
    b,
    pmax: (2 * F) / (PI * b * L),
  }
}

// --- Fracture mechanics -----------------------------------------------------------------

// K_I = Y sigma sqrt(pi a).
export function stressIntensity({ Y = 1, sigma, a }) {
  return Y * sigma * Math.sqrt(PI * a)
}

// Critical crack length a_c = (1/pi) (K_IC / (Y sigma))^2.
export function criticalCrack({ Y = 1, sigma, KIC }) {
  const q = KIC / (Y * sigma)
  return (q * q) / PI
}

// Safety factor on fracture toughness n = K_IC / K_I.
export function fractureSafety({ KIC, KI }) {
  return KIC / KI
}

// --- Thick-walled cylinder (Lame), tension positive -------------------------------------

// A = (pi ri^2 - po ro^2) / (ro^2 - ri^2);  B = (pi - po) ri^2 ro^2 / (ro^2 - ri^2).
// sigma_r = A - B / r^2;  sigma_theta = A + B / r^2.
export function lame({ pi, po, ri, ro, r }) {
  const ri2 = ri * ri
  const ro2 = ro * ro
  const A = (pi * ri2 - po * ro2) / (ro2 - ri2)
  const B = ((pi - po) * ri2 * ro2) / (ro2 - ri2)
  const sigmaR = A - B / (r * r)
  const sigmaT = A + B / (r * r)
  return {
    A,
    B,
    sigmaR,
    sigmaTheta: sigmaT,
    tauMax: (sigmaT - sigmaR) / 2,
  }
}

// --- Statically indeterminate beams (E, I, L) -------------------------------------------

// (a) fixed-fixed, centre load P: M_end = P L / 8, delta_centre = P L^3 / (192 E I).
// (b) fixed-fixed, uniform w: M_end = w L^2 / 12, M_centre = w L^2 / 24, delta_max = w L^4 / (384 E I).
// (c) propped cantilever (fixed A, roller B), uniform w: R_B = 3 w L / 8, R_A = 5 w L / 8,
//     M_A = w L^2 / 8, delta_max about w L^4 / (185 E I).
// (d) propped cantilever, centre load P: R_B = 5 P / 16, R_A = 11 P / 16, M_A = 3 P L / 16,
//     delta_under_load = 7 P L^3 / (768 E I).
export function indeterminateBeam({ kind, E, I, L, load }) {
  const EI = E * I
  if (kind === 'ffPoint') {
    return { MA: (load * L) / 8, MB: (load * L) / 8, MCentre: NaN, RA: load / 2, RB: load / 2, delta: (load * L ** 3) / (192 * EI) }
  }
  if (kind === 'ffUniform') {
    return { MA: (load * L * L) / 12, MB: (load * L * L) / 12, MCentre: (load * L * L) / 24, RA: load * L / 2, RB: load * L / 2, delta: (load * L ** 4) / (384 * EI) }
  }
  if (kind === 'pcUniform') {
    return { MA: (load * L * L) / 8, MB: 0, MCentre: NaN, RA: (5 * load * L) / 8, RB: (3 * load * L) / 8, delta: (load * L ** 4) / (185 * EI) }
  }
  if (kind === 'pcPoint') {
    return { MA: (3 * load * L) / 16, MB: 0, MCentre: NaN, RA: (11 * load) / 16, RB: (5 * load) / 16, delta: (7 * load * L ** 3) / (768 * EI) }
  }
  throw new Error('Unknown beam case.')
}

// --- Plane truss (pin-jointed) -------------------------------------------------------------

// nodes: [[x, y], ...]. members: [{ i, j, A, E }] with 0-based node indices.
// supports: [{ node, dofs: 'x' | 'y' | 'xy' }]. loads: [[node, Fx, Fy]] (0-based).
// Element stiffness (EA/L) [[c², cs, −c², −cs], [cs, s², −cs, −s²], [−c², −cs, c², cs], [−cs, −s², cs, s²]].
// Member force N = (EA/L) [−c, −s, c, s] . u, tension positive.
// Reactions R = K u − F at restrained DOFs.
export function solveTruss({ nodes, members, supports, loads }) {
  const nDof = 2 * nodes.length
  const K = Array.from({ length: nDof }, () => new Array(nDof).fill(0))
  const F = new Array(nDof).fill(0)
  const geo = members.map((m) => {
    const [x1, y1] = nodes[m.i]
    const [x2, y2] = nodes[m.j]
    const Lm = Math.hypot(x2 - x1, y2 - y1)
    if (!(Lm > 0)) throw new Error('A member has zero length.')
    return { c: (x2 - x1) / Lm, s: (y2 - y1) / Lm, Lm }
  })
  members.forEach((m, e) => {
    const { c, s, Lm } = geo[e]
    const k = (m.A * m.E) / Lm
    const dof = [2 * m.i, 2 * m.i + 1, 2 * m.j, 2 * m.j + 1]
    const kl = [
      [c * c, c * s, -c * c, -c * s],
      [c * s, s * s, -c * s, -s * s],
      [-c * c, -c * s, c * c, c * s],
      [-c * s, -s * s, c * s, s * s],
    ]
    for (let a = 0; a < 4; a++) for (let b = 0; b < 4; b++) K[dof[a]][dof[b]] += k * kl[a][b]
  })
  for (const [node, fx, fy] of loads) {
    F[2 * node] += fx
    F[2 * node + 1] += fy
  }
  const fixed = new Set()
  for (const sup of supports) {
    if (sup.dofs.includes('x')) fixed.add(2 * sup.node)
    if (sup.dofs.includes('y')) fixed.add(2 * sup.node + 1)
  }
  const free = []
  for (let d = 0; d < nDof; d++) if (!fixed.has(d)) free.push(d)
  if (free.length === 0) throw new Error('No free degrees of freedom: add members or fewer supports.')
  const Kff = free.map((r) => free.map((c) => K[r][c]))
  const Ff = free.map((r) => F[r])
  // Scale to unit size so the pivot test inside solve() is relative, not absolute.
  const scale = Math.max(0, ...Kff.flat().map(Math.abs))
  if (!(scale > 0)) throw new Error('The truss is singular: it is unstable or under-restrained.')
  let uf
  try {
    uf = solve(
      Kff.map((row) => row.map((v) => v / scale)),
      Ff.map((v) => v / scale),
    )
  } catch {
    throw new Error('The truss is singular: it is unstable or under-restrained.')
  }
  const u = new Array(nDof).fill(0)
  free.forEach((d, k) => (u[d] = uf[k]))
  const N = members.map((m, e) => {
    const { c, s, Lm } = geo[e]
    const k = (m.A * m.E) / Lm
    const du = [u[2 * m.i], u[2 * m.i + 1], u[2 * m.j], u[2 * m.j + 1]]
    return k * (-c * du[0] - s * du[1] + c * du[2] + s * du[3])
  })
  const reactions = []
  for (let d = 0; d < nDof; d++) {
    if (!fixed.has(d)) continue
    let Kd = 0
    for (let c2 = 0; c2 < nDof; c2++) Kd += K[d][c2] * u[c2]
    reactions.push({ dof: d, value: Kd - F[d] })
  }
  return { u, N, reactions }
}

// --- Castigliano deflection (uniform EI), Simpson rule ------------------------------------

// Simpson's rule on [0, L] with n intervals (n even).
function simpson(f, L, n = 2000) {
  const h = L / n
  let s = f(0) + f(L)
  for (let i = 1; i < n; i++) s += (i % 2 === 1 ? 4 : 2) * f(i * h)
  return (s * h) / 3
}

// (a) cantilever, tip load P and uniform w: delta = integral_0^L M m dx / (E I),
//     M(x) = P (L - x) + w (L - x)^2 / 2, m(x) = L - x.
//     Closed form: P L^3 / (3 E I) + w L^4 / (8 E I).
export function castiglianoCantilever({ E, I, L, P, w, n = 2000 }) {
  const EI = E * I
  const integral = simpson((x) => {
    const M = P * (L - x) + (w * (L - x) * (L - x)) / 2
    return M * (L - x)
  }, L, n)
  return {
    numeric: integral / EI,
    closed: (P * L ** 3) / (3 * EI) + (w * L ** 4) / (8 * EI),
  }
}

// (b) simply supported, centre load P: delta = 2 integral_0^(L/2) M m dx / (E I), M = P x / 2, m = x / 2.
//     Closed form: P L^3 / (48 E I).
export function castiglianoSimply({ E, I, L, P, n = 2000 }) {
  const EI = E * I
  const integral = simpson((x) => (P * x * 0.5) * (x * 0.5), L / 2, n)
  return {
    numeric: (2 * integral) / EI,
    closed: (P * L ** 3) / (48 * EI),
  }
}
