// Control systems: second-order step response, Routh-Hurwitz stability, Ziegler-Nichols
// PID tuning and Bode magnitude and phase of a second-order system.

import { PI } from './statics.js'

const DEG = PI / 180
const EPS = 1e-9 // substitute for a zero first-column pivot in the Routh array

// --- Second-order step response -----------------------------------------------------

// Specs for 0 < zeta < 1. Mp in %, tp in s, ts (2 %) ~ 4 / (zeta wn), tr (10-90 %) ~
// (1 + 1.1 zeta + 1.4 zeta^2) / wn is an approximation. NaN outside zeta < 1 for tp.
export function secondOrderSpecs({ wn, zeta }) {
  if (!(zeta < 1)) return { Mp: 0, tp: NaN, ts: NaN, tr: NaN }
  const wd = wn * Math.sqrt(1 - zeta * zeta)
  return {
    Mp: 100 * Math.exp((-zeta * PI) / Math.sqrt(1 - zeta * zeta)),
    tp: PI / wd,
    ts: 4 / (zeta * wn),
    tr: (1 + 1.1 * zeta + 1.4 * zeta * zeta) / wn,
  }
}

// Unit step response y(t) of wn^2 / (s^2 + 2 zeta wn s + wn^2).
export function secondOrderStep({ wn, zeta, t }) {
  if (zeta < 1) {
    // y = 1 - exp(-zeta wn t)(cos wd t + zeta / sqrt(1 - zeta^2) sin wd t)
    const wd = wn * Math.sqrt(1 - zeta * zeta)
    const y = 1 - Math.exp(-zeta * wn * t) * (Math.cos(wd * t) + ((zeta / Math.sqrt(1 - zeta * zeta)) * Math.sin(wd * t)))
    return { y }
  }
  if (zeta === 1) {
    // y = 1 - exp(-wn t)(1 + wn t)
    return { y: 1 - Math.exp(-wn * t) * (1 + wn * t) }
  }
  // Roots s1,2 = -zeta wn +/- wn sqrt(zeta^2 - 1); y = 1 + (s2 e^(s1 t) - s1 e^(s2 t)) / (s1 - s2)
  const root = wn * Math.sqrt(zeta * zeta - 1)
  const s1 = -zeta * wn + root
  const s2 = -zeta * wn - root
  return { y: 1 + (s2 * Math.exp(s1 * t) - s1 * Math.exp(s2 * t)) / (s1 - s2) }
}

// --- Routh-Hurwitz ----------------------------------------------------------------------

// coeffs: polynomial coefficients from the highest power down. Returns the number of
// right-half-plane roots (sign changes in the first column) and marginal = 1 when a whole
// row is zero (roots on the imaginary axis; the count is then not complete).
export function routhHurwitz({ coeffs }) {
  let c = coeffs.map(Number)
  if (c.some((x) => !Number.isFinite(x))) throw new Error('Every coefficient must be a number.')
  while (c.length > 0 && c[0] === 0) c = c.slice(1) // drop leading zeros
  if (c.length < 2) throw new Error('Enter a polynomial of degree 1 or more, with a non-zero leading coefficient.')
  const n = c.length - 1
  const L = Math.floor(n / 2) + 1
  const at = (k) => (k < c.length ? c[k] : 0)
  const rows = [
    Array.from({ length: L }, (_, j) => at(2 * j)),
    Array.from({ length: L }, (_, j) => at(2 * j + 1)),
  ]
  const isZeroRow = (r) => r.every((x) => x === 0)
  let marginal = 0
  if (isZeroRow(rows[0]) || isZeroRow(rows[1])) marginal = 1
  for (let i = 2; i <= n && !marginal; i++) {
    const prev = rows[i - 2]
    const cur = rows[i - 1]
    if (cur[0] === 0) cur[0] = EPS // zero pivot: substitute a small positive value
    const next = Array.from({ length: L }, (_, j) => (j < L - 1 ? (cur[0] * prev[j + 1] - prev[0] * cur[j + 1]) / cur[0] : 0))
    rows.push(next)
    if (isZeroRow(next)) marginal = 1
  }
  const column = rows.map((r) => r[0])
  let rhp = 0
  for (let i = 1; i < column.length; i++) if (Math.sign(column[i]) !== Math.sign(column[i - 1])) rhp++
  return { rhp, marginal, column }
}

// --- Ziegler-Nichols closed-loop PID tuning ------------------------------------------------

// Ku = ultimate gain, Tu = ultimate period (s). Ti = Infinity and Td = 0 when unused.
export function zieglerNicholsP({ Ku }) {
  const Kp = 0.5 * Ku
  return { Kp, Ti: Infinity, Td: 0, Ki: 0, Kd: 0 }
}

export function zieglerNicholsPI({ Ku, Tu }) {
  const Kp = 0.45 * Ku
  const Ti = Tu / 1.2
  return { Kp, Ti, Td: 0, Ki: Kp / Ti, Kd: 0 }
}

export function zieglerNicholsPID({ Ku, Tu }) {
  const Kp = 0.6 * Ku
  const Ti = Tu / 2
  const Td = Tu / 8
  return { Kp, Ti, Td, Ki: Kp / Ti, Kd: Kp * Td }
}

// --- Bode of G(s) = K wn^2 / (s^2 + 2 zeta wn s + wn^2) ----------------------------------------

// r = w / wn. |G| = K / sqrt((1 - r^2)^2 + (2 zeta r)^2); phase = -atan2(2 zeta r, 1 - r^2).
export function bodeSecondOrder({ K, wn, zeta, w }) {
  const r = w / wn
  const a = 1 - r * r
  const b = 2 * zeta * r
  const mag = K / Math.sqrt(a * a + b * b)
  return {
    magDb: 20 * Math.log10(mag),
    phaseDeg: (-Math.atan2(b, a)) / DEG,
  }
}
