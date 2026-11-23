// Bolted joints, rolling bearings, fits, fatigue, welds and helical springs.
// Lengths in mm, forces in N, stresses in MPa unless a name says otherwise.

// --- Bolted joints (Shigley/Budynas 8-2 to 8-5, 8-17 to 8-22) -------------------------------

// Preload from torque: Fi = T / (K d), K = nut factor (about 0.2 for dry steel).
// Returns the proof load Fp = At Sp and the joint stiffness check with kb, km.
export function boltPreload({ T, K = 0.2, d, At, Sp }) {
  const Fi = (T * 1000) / (K * d) // T in N·m, so T·1000 gives N·mm
  return { Fi, Fp: At * Sp, ratio: (At * Sp) / Fi }
}

// Bolt stiffness kb = At E / lb. Member stiffness km from the 30° frustum over one member
// of thickness t, with D = head or nut bearing diameter (Shigley eq. 8-20):
// km = 0.5774 π E d / ln[(1.155 t + D − d)(D + d) / ((1.155 t + D + d)(D − d))]
export function jointStiffness({ E, d, At, lb, t, D }) {
  const kb = (At * E) / lb
  const km = (0.5774 * Math.PI * E * d) / Math.log(((1.155 * t + D - d) * (D + d)) / ((1.155 * t + D + d) * (D - d)))
  const C = kb / (kb + km)
  return { kb, km, C }
}

// Bolt load after external load P is applied: Fb = Fi + C P; member load Fm = Fi − (1 − C) P.
// Separation when Fm would reach zero: P0 = Fi / (1 − C).
export function boltLoad({ Fi, C, P }) {
  const Fb = Fi + C * P
  const Fm = Fi - (1 - C) * P
  const P0 = Fi / (1 - C)
  return { Fb, Fm, P0, separates: Fm <= 0 }
}

// --- Rolling bearings (SKF/ISO 281) -----------------------------------------------------

// L10 = (C/P)^p millions of revolutions, p = 3 for ball bearings and 10/3 for roller bearings.
export function bearingL10({ C, P, type = 'ball' }) {
  const p = type === 'roller' ? 10 / 3 : 3
  return { L10: Math.pow(C / P, p), p }
}

// L10h = 1e6 L10 / (60 n) hours, n in rpm.
export function bearingL10h({ L10, n }) {
  return { L10h: (1e6 * L10) / (60 * n) }
}

// Equivalent radial load P = X Fr + Y Fa, with X and Y supplied by the user (catalogue values).
export function bearingEquivalentLoad({ X, Y, Fr, Fa }) {
  return { P: X * Fr + Y * Fa }
}

// --- Fits (ISO 286-1) ----------------------------------------------------------------------
// Covered: basic sizes up to 500 mm (first row is up to 3 mm), hole H7 with shaft g or h at
// IT6 or IT7 (H7/g6, H7/h6, ...). Shaft p is not included: its deviations are not verified.
// The g deviations are entered from memory of ISO 286-1; check them before production use. Values in µm.

const SIZE_RANGES = [3, 6, 10, 14, 18, 24, 30, 40, 50, 65, 80, 100, 120, 140, 160, 180, 200, 225, 250, 280, 315, 355, 400, 450, 500]
// Upper bounds of ranges (mm): index i covers (SIZE_RANGES[i-1], SIZE_RANGES[i]].

// IT6 and IT7 standard tolerances (µm) per range index above (range up to 3 mm uses the 3 mm row).
const IT6 = [6, 8, 9, 11, 11, 13, 13, 16, 16, 19, 19, 22, 22, 25, 25, 25, 29, 29, 29, 32, 32, 36, 36, 40, 40]
const IT7 = [10, 12, 15, 18, 18, 21, 21, 25, 25, 30, 30, 35, 35, 40, 40, 46, 46, 46, 46, 52, 52, 57, 57, 63, 63]

// Fundamental deviation for shaft g (upper deviation es, negative, µm).
const G_ES = [-2, -4, -5, -6, -6, -7, -7, -9, -9, -10, -10, -12, -12, -14, -14, -15, -15, -16, -16, -17, -17, -18, -18, -20, -20]

function rangeIndex(size) {
  if (!(size > 0) || size > 500) return -1
  const i = SIZE_RANGES.findIndex((u) => size <= u)
  return i < 0 ? -1 : i
}

// Limits in mm for hole H7 and shaft g or h at shaft grade 6 or 7. Null outside the covered subset.
export function fitLimits({ size, shaft = 'h', shaftGrade = 6 }) {
  const i = rangeIndex(size)
  if (i < 0) return null
  const shIT = (shaftGrade === 7 ? IT7[i] : shaftGrade === 6 ? IT6[i] : 0) / 1000
  if (!shIT) return null
  const holeLo = size
  const holeHi = size + IT7[i] / 1000
  let shLo
  let shHi
  if (shaft === 'h') {
    shHi = size
    shLo = size - shIT
  } else if (shaft === 'g') {
    shHi = size + G_ES[i] / 1000
    shLo = shHi - shIT
  } else return null
  return { holeLo, holeHi, shLo, shHi }
}

// Clearance (positive) or interference (negative) between hole and shaft, in mm.
// min = holeLo − shHi, max = holeHi − shLo. A negative min means an interference.
export function fitClearance({ size, shaft = 'h', shaftGrade = 6 }) {
  const L = fitLimits({ size, shaft, shaftGrade })
  if (!L) return null
  return { ...L, minClr: L.holeLo - L.shHi, maxClr: L.holeHi - L.shLo }
}

// --- Fatigue safety factors (Shigley 6-9 to 6-11, 6-13) ---------------------------------------
// Sa, Sm, Se, Sut, Sy in MPa. Se' = 0.5 Sut for steels up to 1400 MPa; Se is an explicit input,
// so Marin factors are applied by the caller: Se = ka kb kc kd ke kf Se'.

export function seFromSut({ Sut, ka = 1, kb = 1, kc = 1, kd = 1, ke = 1, kf = 1 }) {
  const Sep = 0.5 * Sut
  return { Sep, Se: ka * kb * kc * kd * ke * kf * Sep }
}

export function fatigueSafety({ Sa, Sm, Se, Sut, Sy }) {
  const goodman = 1 / (Sa / Se + Sm / Sut)
  const soderberg = 1 / (Sa / Se + Sm / Sy)
  // Gerber: n = ½ (Sut/Sm)² (Sa/Se) [−1 + √(1 + (2 Sm Se / (Sut Sa))²)]
  const gerber = Sm === 0 ? Se / Sa : 0.5 * (Sut / Sm) ** 2 * (Sa / Se) * (-1 + Math.sqrt(1 + (((2 * Sm * Se) / (Sut * Sa)) ** 2)))
  return { goodman, soderberg, gerber }
}

// --- Welded fillet joints (Shigley 9-2 to 9-6) -----------------------------------------------
// Single fillet of length L, leg h (mm). Throat t = 0.707 h. Direct shear from F (N) over the throat,
// bending from M (N·mm) on the throat as tau_b = 6 M / (0.707 h L²). Resultant is the root-sum-square,
// compared with the allowable shear tauAllow (MPa). Approximate: check the combination rule.
export function filletWeld({ h, F, M = 0, L, tauAllow }) {
  const t = 0.707 * h
  const A = t * L
  const tauDirect = F / A
  const tauBend = (6 * M) / (t * L * L)
  const tau = Math.sqrt(tauDirect * tauDirect + tauBend * tauBend)
  return { t, A, tauDirect, tauBend, tau, f: F / L, n: tauAllow / tau }
}

// --- Helical springs (Shigley 10-1 to 10-6) ----------------------------------------------------

// Spring index C = D/d and Wahl factor Kw = (4C − 1)/(4C − 4) + 0.615/C.
export function springWahl({ D, d }) {
  const C = D / d
  return { C, Kw: (4 * C - 1) / (4 * C - 4) + 0.615 / C }
}

// tau = Kw 8 F D / (pi d³), y = 8 F D³ N / (G d⁴), k = G d⁴ / (8 D³ N), solid height Ls = d (Nt) with Nt = Na + 2 (ends closed and ground).
export function springRate({ F, D, d, Na, G, Kw }) {
  const tau = (Kw * 8 * F * D) / (Math.PI * d ** 3)
  const y = (8 * F * D ** 3 * Na) / (G * d ** 4)
  const k = (G * d ** 4) / (8 * D ** 3 * Na)
  const Nt = Na + 2
  const Ls = d * Nt
  return { tau, y, k, Ls, Nt }
}
