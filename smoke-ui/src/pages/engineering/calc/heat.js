// Heat transfer: conduction, convection, radiation, fins, lumped capacitance,
// and forced convection. SI units throughout (W, m, K, W/(m K)).

import { PI } from './statics.js'

export const SIGMA = 5.670374419e-8 // Stefan-Boltzmann constant, W/(m^2 K^4)

// Plane wall conduction. Temperatures in K or degC (only the difference matters).
export function planeWall({ k, A, L, T1, T2 }) {
  return {
    q: (k * A * (T1 - T2)) / L,
    R: L / (k * A),
  }
}

// Hollow cylinder conduction, inner radius r1, outer radius r2, length L.
export function cylinderWall({ k, L, r1, r2, T1, T2 }) {
  const R = Math.log(r2 / r1) / (2 * PI * k * L)
  return { q: (T1 - T2) / R, R }
}

// Convection: q = h A (Ts - Tinf).
export function convection({ h, A, Ts, Tinf }) {
  return {
    q: h * A * (Ts - Tinf),
    R: 1 / (h * A),
  }
}

// Overall heat transfer coefficient for a plane wall with convection on both sides.
export function overallPlaneWall({ h1, h2, k, L, A, T1, T2 }) {
  const R = 1 / (h1 * A) + L / (k * A) + 1 / (h2 * A)
  const U = 1 / (R * A)
  return { q: (T1 - T2) / R, R, U }
}

// Net radiation exchange between a surface and its surroundings (temperatures in K).
export function radiation({ eps, A, Ts, Tsur }) {
  return { q: eps * SIGMA * A * (Ts ** 4 - Tsur ** 4) }
}

// Lumped capacitance: temperature of a body cooled by convection (Ti, Tinf in K).
// Valid when the Biot number Bi = h Lc / k is below about 0.1, Lc = V / A.
export function lumpedCapacitance({ rho, c, V, A, h, k, Ti, Tinf, t }) {
  const Lc = V / A
  const Bi = (h * Lc) / k
  const tau = (rho * c * V) / (h * A)
  return {
    Bi,
    valid: Bi < 0.1,
    tau,
    T: Tinf + (Ti - Tinf) * Math.exp(-t / tau),
  }
}

// Pin fin or straight fin efficiency, in the thin-fin, insulated-tip form.
// geometry 'pin': m = sqrt(4 h / (k D)), P = pi D, A = pi D^2 / 4.
// geometry 'plate': m = sqrt(2 h / (k t)) per unit width (t = thickness).
export function finEfficiency({ h, k, L, geometry, D, t }) {
  const m = geometry === 'pin' ? Math.sqrt((4 * h) / (k * D)) : Math.sqrt((2 * h) / (k * t))
  const mL = m * L
  return { m, mL, efficiency: Math.tanh(mL) / mL }
}

// Log-mean temperature difference for a heat exchanger. dT1 and dT2 are the
// temperature differences at the two ends (same units). Returns dT1 when they are equal.
export function lmtd({ dT1, dT2 }) {
  if (Math.abs(dT1 - dT2) < 1e-9) return { dTlm: dT1 }
  return { dTlm: (dT1 - dT2) / Math.log(dT1 / dT2) }
}

// Forced convection inside a smooth tube, Dittus-Boelter correlation.
// Valid for Re >= 1e4, 0.6 <= Pr <= 160, L/D >= 10. heating: true when the fluid is heated.
export function dittusBoelter({ Re, Pr, k, D, heating = true }) {
  const n = heating ? 0.4 : 0.3
  const Nu = 0.023 * Math.pow(Re, 0.8) * Math.pow(Pr, n)
  return { Nu, h: (Nu * k) / D }
}
