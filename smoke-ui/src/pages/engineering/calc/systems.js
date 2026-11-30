// Belt and chain drives, pump and fan systems, cylinders, pipes, psychrometric and refrigeration extras,
// fins, view factors and natural convection. SI units throughout unless a name says otherwise.
// Speeds of rotation are in rpm where a name says n or N.

import { satPressure } from './power.js'

// --- Belt drives (Shigley) -----------------------------------------------------------------

// v = pi d n / 60 (m/s); d in m, n in rpm.
// Centrifugal tension Fc = m v²; m is the belt mass per unit length (kg/m).
// Open belt wrap: phi = pi − 2 asin((D − d)/(2C)); D, d, C in m.
// Euler ratio F1/F2 = exp(f phi); f is the friction coefficient, phi in rad.
// Power transmitted H = (F1 − F2) v, in W when forces are in N.
export function beltDrive({ d, D, C, n, m, f, F1 }) {
  const v = (Math.PI * d * n) / 60
  const Fc = m * v * v
  const sinArg = (D - d) / (2 * C)
  const phi = Math.PI - 2 * Math.asin(sinArg)
  const ratio = Math.exp(f * phi)
  const F2 = F1 / ratio
  const power = (F1 - F2) * v
  return { v, Fc, phi, ratio, F2, power, valid: Math.abs(sinArg) <= 1 }
}

// --- Chain drive ------------------------------------------------------------------------------

// Pitch line speed v = N1 p n / 60000 (m/s); p is the pitch in mm, N1 the driver teeth, n its rpm.
// Link estimate (Shigley): L/p = 2C/p + (N1 + N2)/2 + [(N2 − N1)/(2 pi)]² (p/C).
// C and p share the same unit (mm), so the result is a link count (round up to an even integer in practice).
export function chainDrive({ N1, N2, p, n, C }) {
  const v = (N1 * p * n) / 60000
  const links = (2 * C) / p + (N1 + N2) / 2 + Math.pow((N2 - N1) / (2 * Math.PI), 2) * (p / C)
  return { v, links }
}

// --- Pump and fan affinity laws (Munson, Fluid Mechanics) --------------------------------------

// Same impeller, speed change: Q2 = Q1 (N2/N1), H2 = H1 (N2/N1)², P2 = P1 (N2/N1)³.
// Same speed, diameter change: Q ∝ D³, H ∝ D², P ∝ D⁵.
export function affinitySpeed({ Q1, H1, P1, N1, N2 }) {
  const r = N2 / N1
  return { Q2: Q1 * r, H2: H1 * r * r, P2: P1 * r * r * r }
}

export function affinityDiameter({ Q1, H1, P1, D1, D2 }) {
  const r = D2 / D1
  return { Q2: Q1 * r ** 3, H2: H1 * r * r, P2: P1 * r ** 5 }
}

// --- Pump operating point (closed form) ---------------------------------------------------------

// System head H = Hstatic + K Q²; pump curve H = H0 − a Q².
// Intersection: Q² = (H0 − Hstatic) / (a + K), so Q = sqrt(...), H = Hstatic + K Q².
// Specific speed Ns = N sqrt(Q) / H^0.75 with N in rpm, Q in m³/s, H in m.
export function pumpOperatingPoint({ Hstatic, K, H0, a, N }) {
  const Q2 = (H0 - Hstatic) / (a + K)
  if (!(Q2 >= 0)) return { valid: false, Q: NaN, H: NaN, Ns: NaN }
  const Q = Math.sqrt(Q2)
  const H = Hstatic + K * Q2
  const Ns = H > 0 ? (N * Math.sqrt(Q)) / Math.pow(H, 0.75) : NaN
  return { valid: true, Q, H, Ns }
}

// --- Net positive suction head available (Cengel, Munson) ------------------------------------

// NPSHa = (Patm − Pv)/(rho g) + z − hf; pressures in Pa, z and hf in m.
// z is the static height of the free surface above the pump centreline (negative if below).
export function npshAvailable({ Patm, Pv, rho, z, hf, g = 9.81 }) {
  return (Patm - Pv) / (rho * g) + z - hf
}

// --- Hydraulic cylinder (Shigley, Munson) ------------------------------------------------------

// Bore side: F = p A, A = pi D²/4. Rod side: F = p (A − Arod), Arod = pi d²/4.
// Piston speed v = Q / A (bore side) or Q / (A − Arod) (rod side); required flow is Q = v A.
export function cylinder({ p, D, d, Q, side }) {
  const A = (Math.PI * D * D) / 4
  const Arod = (Math.PI * d * d) / 4
  const Aeff = side === 'rod' ? A - Arod : A
  return {
    A,
    Aeff,
    F: p * Aeff,
    v: Q / Aeff,
  }
}

// Required pump flow for a target piston speed v on the chosen side (m³/s).
export function cylinderFlow({ v, D, d, side }) {
  const A = (Math.PI * D * D) / 4
  const Arod = (Math.PI * d * d) / 4
  return v * (side === 'rod' ? A - Arod : A)
}

// --- Pipe sizing (Munson) --------------------------------------------------------------------------

// V = Q / (pi D² / 4). Water recommended range: suction 1 to 3 m/s, discharge 1 to 3 m/s (inputs).
export function pipeSizing({ Q, D, vMin, vMax }) {
  const A = (Math.PI * D * D) / 4
  const V = Q / A
  return { V, A, inRange: V >= vMin && V <= vMax }
}

// --- Psychrometric extras (Cengel) -------------------------------------------------------------------

// Relative humidity phi = pv / psat (fraction). Humidity ratio W = 0.622 pv / (p − pv), pressures in Pa.
export function relHumidity({ pv, psat }) {
  return pv / psat
}

export function humidityRatio({ pv, p }) {
  return (0.622 * pv) / (p - pv)
}

// Magnus dew point: alpha = ln(phi) + 17.62 T / (243.12 + T); Td = 243.12 alpha / (17.62 − alpha).
// phi is the relative humidity as a fraction (0 to 1), T in °C.
export function dewPointMagnus({ T, phi }) {
  const alpha = Math.log(phi) + (17.62 * T) / (243.12 + T)
  return (243.12 * alpha) / (17.62 - alpha)
}

// Moist air enthalpy h = 1.006 T + W (2501 + 1.86 T) kJ/kg dry air; T in °C.
export function moistEnthalpy({ T, W }) {
  return 1.006 * T + W * (2501 + 1.86 * T)
}

// Moist air state from dry-bulb T (°C), vapour pressure pv (Pa) and total pressure P (kPa).
// Saturation pressure comes from power.js; phi, W, dew point and enthalpy follow from pv.
export function moistAir({ T, pv, P }) {
  const psat = satPressure({ T })
  const phi = relHumidity({ pv, psat })
  const W = humidityRatio({ pv, p: P * 1000 })
  return { psat, phi, W, Tdp: dewPointMagnus({ T, phi }), h: moistEnthalpy({ T, W }) }
}

// --- Refrigeration extras (Cengel) ------------------------------------------------------------------

// Carnot COPs from absolute temperatures TL and TH (K).
// Refrigerator COP_R = TL / (TH − TL); heat pump COP_HP = TH / (TH − TL) = COP_R + 1.
export function carnotCOP({ TL, TH }) {
  const copR = TL / (TH - TL)
  return { copR, copHP: TH / (TH - TL) }
}

// Ideal COP check: an actual COP above the Carnot limit is impossible (returns true when consistent).
export function idealCOPCheck({ COP, TL, TH, heatPump = false }) {
  const { copR, copHP } = carnotCOP({ TL, TH })
  const limit = heatPump ? copHP : copR
  return { limit, consistent: COP <= limit }
}

// Ideal-gas isentropic compressor work per unit mass, w = cp T1 ((P2/P1)^((k−1)/k) − 1) / eta.
// cp in J/(kg K), T1 in K. Returns J/kg.
export function compressorWork({ cp, T1, P1, P2, k, eta = 1 }) {
  return (cp * T1 * (Math.pow(P2 / P1, (k - 1) / k) - 1)) / eta
}

// --- Fins (Cengel, Incropera) ---------------------------------------------------------------------------

// m = sqrt(h P / (k A)); P perimeter (m), A cross-section (m²), h (W/m²K), k (W/mK).
// Corrected length Lc = L + t/2 for a rectangular fin with tip convection neglected otherwise.
// Efficiency eta = tanh(m Lc) / (m Lc). Heat rate q = sqrt(h P k A) theta_b tanh(m Lc).
export function finRectangular({ h, k, t, w, L, theta }) {
  const P = 2 * (w + t)
  const A = w * t
  const m = Math.sqrt((h * P) / (k * A))
  const Lc = L + t / 2
  const mL = m * Lc
  const eta = Math.tanh(mL) / mL
  const q = Math.sqrt(h * P * k * A) * theta * Math.tanh(mL)
  return { m, Lc, mL, eta, q, P, A }
}

// --- View factor, coaxial parallel disks (Incropera, Hottel) ------------------------------------------

// R1 = r1/L, R2 = r2/L, S = 1 + (1 + R2²)/R1².
// F12 = 0.5 [S − sqrt(S² − 4 (r2/r1)²)].
export function viewFactorDisks({ r1, r2, L }) {
  const R1 = r1 / L
  const R2 = r2 / L
  const S = 1 + (1 + R2 * R2) / (R1 * R1)
  const disc = S * S - 4 * (r2 / r1) * (r2 / r1)
  return { R1, R2, S, F12: 0.5 * (S - Math.sqrt(disc)), valid: disc >= 0 }
}

// --- Natural convection, vertical plate, Churchill-Chu (Cengel, Incropera) ------------------------------

// Ra = g beta dT L³ / (nu alpha); ideal gas beta = 1/T (K).
export function rayleigh({ g = 9.81, beta, dT, L, nu, alpha }) {
  return (g * beta * dT * L * L * L) / (nu * alpha)
}

// Nu = { 0.825 + 0.387 Ra^(1/6) / [1 + (0.492/Pr)^(9/16)]^(8/27) }², h = Nu k / L.
export function churchillChu({ Ra, Pr, k, L }) {
  const inner = 0.825 + (0.387 * Math.pow(Ra, 1 / 6)) / Math.pow(1 + Math.pow(0.492 / Pr, 9 / 16), 8 / 27)
  const Nu = inner * inner
  return { Nu, h: (Nu * k) / L }
}
