// Machine elements, part A. SI units: N, m, Pa. Journal speed N in rev/s; belt and chain speed N in rpm.

// Reliability factor a1, by reliability in percent.
const A1 = { 90: 1, 95: 0.62, 96: 0.53, 97: 0.44, 98: 0.33, 99: 0.21 }

// Rolling bearing life. P = X Fr + Y Fa when P is not given.
// L10 = (C/P)^p million revolutions, p = 3 ball, 10/3 roller.
// L10h = 1e6 (C/P)^p / (60 n) hours, n in rpm.
// Adjusted life = a1 L10.
// Required C = P (Lh 60 n / 1e6)^(1/p) for a target life Lh in hours (basic rating).
export function bearingLife({ C, P, X, Y, Fr, Fa, n, p, reliability, targetHours }) {
  const load = Number.isFinite(P) ? P : X * Fr + Y * Fa
  const L10 = (C / load) ** p
  const L10h = (1e6 * L10) / (60 * n)
  const a1 = A1[reliability]
  return {
    P: load,
    L10,
    L10h,
    adjusted: a1 * L10,
    adjustedHours: a1 * L10h,
    requiredC: load * ((targetHours * 60 * n) / 1e6) ** (1 / p),
  }
}

// Journal bearing, Petroff and Sommerfeld. r, c, L, W in m and N; N in rev/s; mu in Pa s.
// Bearing pressure P = W / (2 r L) (Pa).
// Petroff friction coefficient f = 2 pi^2 mu N (r/c) / P.
// Friction torque T = f W r (N m). Power loss = 2 pi N T (W).
// Sommerfeld number S = (r/c)^2 mu N / P.
export function journalBearing({ r, c, L, W, N, mu }) {
  const P = W / (2 * r * L)
  const f = (2 * Math.PI ** 2 * mu * N * (r / c)) / P
  const T = f * W * r
  const loss = 2 * Math.PI * N * T
  const S = ((r / c) ** 2 * mu * N) / P
  return { P, f, T, loss, S }
}

// Parallel key. Shear force F_s = tau_a w L (N). Crushing force F_c = sigma_c (h/2) L (N).
// Torque capacity T = min(F_s, F_c) d/2 (N m).
export function parallelKey({ d, w, h, L, tauA, sigmaC }) {
  const Fs = tauA * w * L
  const Fc = sigmaC * (h / 2) * L
  return { Fs, Fc, T: Math.min(Fs, Fc) * (d / 2) }
}

// Open flat belt. Length L = 2C + pi(D + d)/2 + (D - d)^2/(4C) (m).
// Small-pulley wrap theta = pi - 2 asin((D - d)/(2C)) (rad).
// Tension ratio T1/T2 = exp(mu theta), so T2 = T1 / ratio.
// Belt speed v = pi d N/60 (m/s, N in rpm on the small pulley). Power P = (T1 - T2) v (W).
export function openBelt({ C, D, d, mu, N, T1 }) {
  const L = 2 * C + (Math.PI * (D + d)) / 2 + (D - d) ** 2 / (4 * C)
  const theta = Math.PI - 2 * Math.asin((D - d) / (2 * C))
  const ratio = Math.exp(mu * theta)
  const T2 = T1 / ratio
  const v = (Math.PI * d * N) / 60
  return { L, theta, ratio, T2, v, P: (T1 - T2) * v }
}

// Roller chain. Pitch-line speed v = z p N / 60000 (m/s, p in mm, N in rpm).
// Chain tension T = P x 1000 / v (N, P in kW).
export function chainDrive({ z, p, N, P }) {
  const v = (z * p * N) / 60000
  return { v, T: v > 0 ? (P * 1000) / v : NaN }
}
