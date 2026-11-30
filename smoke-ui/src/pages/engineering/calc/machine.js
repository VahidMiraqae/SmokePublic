// Machine elements and part design: bolts, helical springs, gear trains,
// fatigue, fits and tolerance stacks. SI units throughout (N, m, Pa, W, rpm).

import { PI } from './statics.js'

// --- Bolts -----------------------------------------------------------------------

// Tensile stress area of an ISO metric thread (d = nominal diameter, p = pitch, both m).
export function boltStressArea({ d, p }) {
  return (PI / 4) * Math.pow(d - 0.9382 * p, 2)
}

// Preload from applied tightening torque: T = K F d, so F = T / (K d).
// K is the nut factor: about 0.20 for dry threads, 0.15 for lubricated.
export function boltPreloadFromTorque({ T, d, K = 0.2 }) {
  return { preload: T / (K * d) }
}

// Tightening torque needed for a target preload.
export function boltTorqueForPreload({ F, d, K = 0.2 }) {
  return { torque: K * F * d }
}

// --- Helical compression spring ----------------------------------------------------

// G = shear modulus, d = wire diameter, D = mean coil diameter, Na = active coils.
export function helicalSpring({ G, d, D, Na, F }) {
  const C = D / d
  const k = (G * d ** 4) / (8 * D ** 3 * Na)
  const Kw = (4 * C - 1) / (4 * C - 4) + 0.615 / C // Wahl factor
  const tau = (Kw * 8 * F * D) / (PI * d ** 3)
  return { k, C, Kw, tau, deflection: F / k }
}

// --- Gear train ----------------------------------------------------------------------

// Two-gear train. N1 = driver teeth, N2 = driven teeth, n1 = driver speed (rpm),
// T1 = driver torque (N m), eta = mesh efficiency.
export function gearTrain({ N1, N2, n1, T1, eta = 1 }) {
  const i = N2 / N1
  const n2 = n1 / i
  const T2 = T1 * i * eta
  const omega1 = (2 * PI * n1) / 60
  return {
    ratio: i,
    n2,
    T2,
    power: T1 * omega1,
  }
}

// Shaft power from torque (N m) and speed (rpm).
export function shaftPower({ T, n }) {
  return { P: (T * 2 * PI * n) / 60 }
}

// --- Fatigue ---------------------------------------------------------------------------

// Modified Goodman: 1/n = sa/Se + sm/Sut. sa = alternating stress, sm = mean stress,
// Se = endurance limit, Sut = ultimate tensile strength (all Pa).
export function fatigueGoodman({ sa, sm, Se, Sut }) {
  const n = 1 / (sa / Se + sm / Sut)
  return { n }
}

// --- Fits and tolerance stacks ---------------------------------------------------------

// Clearance fit between a hole and a shaft (limits in m, hole larger than shaft = clearance).
export function clearanceFit({ holeMin, holeMax, shaftMin, shaftMax }) {
  const minClearance = holeMin - shaftMax
  const maxClearance = holeMax - shaftMin
  return {
    minClearance,
    maxClearance,
    type: minClearance >= 0 ? 'clearance' : maxClearance <= 0 ? 'interference' : 'transition',
  }
}

// Linear tolerance stack: tolerances are the +/- values of each dimension.
// Worst case adds them; root-sum-square (RSS) combines them statistically.
export function toleranceStack({ tolerances }) {
  const worstCase = tolerances.reduce((s, t) => s + Math.abs(t), 0)
  const rss = Math.sqrt(tolerances.reduce((s, t) => s + t * t, 0))
  return { worstCase, rss }
}
