// Stability and dynamics helpers: column buckling (Euler and Johnson), Mohr's circle for
// plane stress, torsional natural frequency of shafts and discs, and frequency response
// (Bode) of first- and second-order systems. SI units (m, kg, N, Pa, rad/s). Angles in deg.
// Pure functions, no React.

const PI = Math.PI
const DEG = PI / 180

// --- Column buckling --------------------------------------------------------------

// End condition factors K. Keys match the Choice values used by the tab.
export const END_K = { fixedFixed: 0.5, fixedPinned: 0.7, pinnedPinned: 1.0, fixedFree: 2.0 }

// r = sqrt(I/A); slenderness = K L / r; Cc = sqrt(2 pi^2 E / Sy).
// Euler: Pcr = pi^2 E I / (K L)^2 when KL/r > Cc.
// Johnson: sigma_cr = Sy [1 - Sy (KL/r)^2 / (4 pi^2 E)] when KL/r <= Cc; Pcr = sigma_cr A.
// Allowable load = Pcr / n.
export function bucklingLoad({ E, Sy, L, K, A, I, n = 1 }) {
  const KL = K * L
  const r = Math.sqrt(I / A)
  const slenderness = KL / r
  const Cc = Math.sqrt((2 * PI * PI * E) / Sy)
  const euler = slenderness > Cc
  const sigmaCr = euler
    ? (PI * PI * E) / (slenderness * slenderness)
    : Sy * (1 - (Sy * slenderness * slenderness) / (4 * PI * PI * E))
  const Pcr = sigmaCr * A
  return { r, slenderness, Cc, euler, method: euler ? 'Euler' : 'Johnson', sigmaCr, Pcr, Pallow: Pcr / n }
}

// --- Mohr's circle, plane stress ------------------------------------------------------

// sx, sy, txy in Pa. Returns the circle centre and radius, principal stresses, max shear,
// principal angle thetaP (deg, from the x axis) and von Mises stress.
// points: sample points [sigma, tau] on the circle, for a plot (n points over a full turn).
export function mohrCircle({ sx, sy, txy, n = 73 }) {
  const C = (sx + sy) / 2
  const R = Math.sqrt(((sx - sy) / 2) ** 2 + txy * txy)
  const s1 = C + R
  const s2 = C - R
  const thetaP = (0.5 * Math.atan2(2 * txy, sx - sy)) / DEG
  const vonMises = Math.sqrt(s1 * s1 - s1 * s2 + s2 * s2)
  const points = []
  for (let i = 0; i < n; i++) {
    const t = (2 * PI * i) / (n - 1)
    points.push([C + R * Math.cos(t), R * Math.sin(t)])
  }
  return { C, R, s1, s2, tauMax: R, thetaP, vonMises, points }
}

// --- Torsional vibration --------------------------------------------------------------

// Shaft torsional stiffness kt = G J / L with J = pi d^4 / 32; kt = G d^4 pi / (32 L). d, L in m, G in Pa.
export function shaftStiffness({ G, d, L }) {
  return (G * PI * d ** 4) / (32 * L)
}

// Two discs (J1, J2 in kg m^2) on a shaft of stiffness kt: wn = sqrt(kt (J1 + J2) / (J1 J2)).
export function torsionTwoDisc({ G, d, L, J1, J2 }) {
  const kt = shaftStiffness({ G, d, L })
  const wn = Math.sqrt((kt * (J1 + J2)) / (J1 * J2))
  return { kt, wn, fn: wn / (2 * PI) }
}

// One rotor on a shaft, other end grounded: wn = sqrt(kt / J).
export function torsionRotorToGround({ G, d, L, J }) {
  const kt = shaftStiffness({ G, d, L })
  const wn = Math.sqrt(kt / J)
  return { kt, wn, fn: wn / (2 * PI) }
}

// --- Bode / frequency response ----------------------------------------------------------

// G(s) = K / (tau s + 1). Corner frequency 1/tau. |G| = K / sqrt(1 + (w tau)^2), phase = -atan(w tau).
export function bodeFirstOrder({ K, tau, w }) {
  const wt = w * tau
  const mag = K / Math.sqrt(1 + wt * wt)
  return {
    magDb: 20 * Math.log10(mag),
    phaseDeg: -Math.atan(wt) / DEG,
    corner: 1 / tau,
  }
}

// G(s) = wn^2 / (s^2 + 2 zeta wn s + wn^2). r = w / wn.
// |G| = 1 / sqrt((1 - r^2)^2 + (2 zeta r)^2); phase = -atan2(2 zeta r, 1 - r^2).
// Mr = 1 / (2 zeta sqrt(1 - zeta^2)) is the resonance peak, for zeta < 0.707 only (NaN otherwise).
export function bodeSecondOrder({ wn, zeta, w }) {
  const r = w / wn
  const a = 1 - r * r
  const b = 2 * zeta * r
  const mag = 1 / Math.sqrt(a * a + b * b)
  const Mr = zeta > 0 && zeta < 0.707 ? 1 / (2 * zeta * Math.sqrt(1 - zeta * zeta)) : NaN
  return {
    magDb: 20 * Math.log10(mag),
    phaseDeg: -Math.atan2(b, a) / DEG,
    Mr,
  }
}
