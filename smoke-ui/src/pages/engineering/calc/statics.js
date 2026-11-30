// Statics: beam reactions, deflection, section properties, stress.
// SI units throughout (N, m, Pa). Each calculator takes plain numbers and
// returns plain numbers, so the UI and the checks use the same code.

export const PI = Math.PI

// --- Beams -----------------------------------------------------------------

// Simply supported beam, one point load P at distance a from the left support.
export function simplySupportedPoint({ L, a, P, E, I }) {
  const b = L - a
  return {
    RA: (P * b) / L,
    RB: (P * a) / L,
    Mmax: (P * a * b) / L, // at the load
    deflectionAtLoad: (P * a * a * b * b) / (3 * E * I * L),
  }
}

// Simply supported beam, uniform load w (N/m) over the whole span.
export function simplySupportedUniform({ L, w, E, I }) {
  return {
    RA: (w * L) / 2,
    RB: (w * L) / 2,
    Mmax: (w * L * L) / 8,
    deflectionMax: (5 * w * L ** 4) / (384 * E * I),
  }
}

// Cantilever, end point load P.
export function cantileverEndLoad({ L, P, E, I }) {
  return {
    Rfixed: P,
    Mmax: P * L, // at the wall
    deflectionTip: (P * L ** 3) / (3 * E * I),
  }
}

// Cantilever, uniform load w (N/m).
export function cantileverUniform({ L, w, E, I }) {
  return {
    Rfixed: w * L,
    Mmax: (w * L * L) / 2,
    deflectionTip: (w * L ** 4) / (8 * E * I),
  }
}

// --- Section properties (about the centroidal axis) -------------------------

export function rectangleSection({ b, h }) {
  return { A: b * h, I: (b * h ** 3) / 12, S: (b * h * h) / 6 }
}

export function solidCircleSection({ d }) {
  return {
    A: (PI * d * d) / 4,
    I: (PI * d ** 4) / 64,
    S: (PI * d ** 3) / 32,
    J: (PI * d ** 4) / 32,
  }
}

export function hollowCircleSection({ D, d }) {
  return {
    A: (PI * (D * D - d * d)) / 4,
    I: (PI * (D ** 4 - d ** 4)) / 64,
    S: (PI * (D ** 4 - d ** 4)) / (32 * D),
    J: (PI * (D ** 4 - d ** 4)) / 32,
  }
}

// --- Stress ----------------------------------------------------------------

export function axialStress({ F, A }) {
  return F / A
}

export function bendingStress({ M, c, I }) {
  return (M * c) / I
}

export function torsionShear({ T, r, J }) {
  return (T * r) / J
}

// Plane stress: principal stresses, max in-plane shear, von Mises stress.
export function planeStress({ sx, sy, txy }) {
  const avg = (sx + sy) / 2
  const R = Math.hypot((sx - sy) / 2, txy)
  const s1 = avg + R
  const s2 = avg - R
  const vonMises = Math.sqrt(sx * sx + sy * sy - sx * sy + 3 * txy * txy)
  return { s1, s2, tauMax: R, vonMises }
}

// Thin-walled pressure vessel (r = mean radius, t = wall thickness).
export function thinCylinderStress({ p, r, t }) {
  return { hoop: (p * r) / t, axial: (p * r) / (2 * t) }
}

// Solid shaft under bending M and torque T, sized so that the max shear
// stress (max-shear theory) equals tauAllow: d = [16*sqrt(M^2+T^2) / (pi*tau)]^(1/3).
export function shaftDiameter({ M, T, tauAllow }) {
  return Math.cbrt((16 * Math.hypot(M, T)) / (PI * tauAllow))
}

// Same shaft: max shear stress for a given diameter.
export function shaftMaxShear({ M, T, d }) {
  return (16 * Math.hypot(M, T)) / (PI * d ** 3)
}

// Factor of safety on yield with von Mises stress.
export function safetyFactorYield({ vonMises, Sy }) {
  return Sy / vonMises
}
