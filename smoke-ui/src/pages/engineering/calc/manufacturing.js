// Manufacturing: turning, casting solidification, welding heat input, sheet bending,
// process capability and GD&T position. Units are those each process is quoted in (stated per function).

import { PI } from './statics.js'
import { normalCdf } from './special.js'

// Riser modulus must be at least this multiple of the casting modulus.
export const RISER_RATIO = 1.2

// --- Turning (D, a_p in mm; N in rpm; f in mm/rev) ----------------------------

// v = π D N / 1000 (m/min)
// feed rate = f N (mm/min)
// MRR = π D f a_p N (mm³/min)
// P = k_c f a_p v / 60000 (kW), k_c in N/mm²
// Taylor v T^n = C, so T = (C / v)^(1/n) (min)
export function turning({ D, N, f, ap, kc, C, n }) {
  const v = (PI * D * N) / 1000
  return {
    v,
    feed: f * N,
    mrr: PI * D * f * ap * N,
    power: (kc * f * ap * v) / 60000,
    toolLife: Math.pow(C / v, 1 / n),
  }
}

// --- Casting solidification (Chvorinov), cm and min ----------------------------

// M = V / A (cm)
// t = B M² (min), B in min/cm²
// riser modulus Mr = Vr / Ar (cm); ratio = Mr / M (pass when at least RISER_RATIO)
export function solidification({ V, A, B, Vr, Ar }) {
  const M = V / A
  const Mr = Vr / Ar
  return { M, t: B * M * M, Mr, ratio: Mr / M }
}

// --- Welding heat input --------------------------------------------------------

// H = η V I 60 / (v × 1000) (kJ/mm), v is the travel speed in mm/min
export function heatInput({ V, I, v, eta }) {
  return { H: (eta * V * I * 60) / (v * 1000) }
}

// --- Sheet-metal bending (K-factor), mm ----------------------------------------

// BA = (π θ / 180)(R + K t)
// OSSB = tan(θ / 2)(R + t)
// BD = 2 OSSB − BA
// flat length = L1 + L2 − BD (L1, L2 are outside flange lengths)
export function sheetBend({ t, R, thetaDeg, K, L1, L2 }) {
  const BA = ((PI * thetaDeg) / 180) * (R + K * t)
  const OSSB = Math.tan((PI * thetaDeg) / 360) * (R + t)
  const BD = 2 * OSSB - BA
  return { BA, OSSB, BD, flatLength: L1 + L2 - BD }
}

// --- Process capability (normal model) -----------------------------------------

// Cp = (USL − LSL) / (6 σ)
// Cpk = min(USL − μ, μ − LSL) / (3 σ)
// defects (ppm) = 10⁶ [Φ(−(USL − μ)/σ) + Φ((LSL − μ)/σ)]
export function capability({ USL, LSL, mu, sigma }) {
  return {
    Cp: (USL - LSL) / (6 * sigma),
    Cpk: Math.min(USL - mu, mu - LSL) / (3 * sigma),
    ppm: 1e6 * (normalCdf(-(USL - mu) / sigma) + normalCdf((LSL - mu) / sigma)),
  }
}

// --- GD&T position tolerance, sizes in mm --------------------------------------

// deviation = 2 √(dX² + dY²)
// bonus = actual − MMC (hole), MMC − actual (shaft)
// allowable = T + bonus
// virtual condition = MMC − T (hole), MMC + T (shaft)
// margin = allowable − deviation (pass when at least 0)
// outside = 1 when the actual size is outside the [LMC, MMC] range
function position(isHole, { mmc, lmc, T, actual, dX, dY }) {
  const deviation = 2 * Math.sqrt(dX * dX + dY * dY)
  const bonus = isHole ? actual - mmc : mmc - actual
  const allowable = T + bonus
  const lo = Math.min(mmc, lmc)
  const hi = Math.max(mmc, lmc)
  return {
    deviation,
    bonus,
    allowable,
    virtual: isHole ? mmc - T : mmc + T,
    margin: allowable - deviation,
    outside: actual < lo || actual > hi ? 1 : 0,
  }
}

export function positionHole(p) {
  return position(true, p)
}

export function positionShaft(p) {
  return position(false, p)
}
