// Dynamics: kinematics, projectiles, vibration, impact, rolling and friction.
// SI units throughout (m, s, kg, N, rad). g is standard gravity.

import { PI } from './statics.js'

export const G = 9.80665

// --- Kinematics (constant acceleration) --------------------------------------

export function constantAcceleration({ v0, a, t }) {
  return {
    v: v0 + a * t,
    s: v0 * t + 0.5 * a * t * t,
  }
}

// --- Projectile (no drag, launched from ground level) -------------------------

export function projectile({ v0, angleDeg, g = G }) {
  const th = (angleDeg * PI) / 180
  const vx = v0 * Math.cos(th)
  const vy = v0 * Math.sin(th)
  return {
    range: (v0 * v0 * Math.sin(2 * th)) / g,
    maxHeight: (vy * vy) / (2 * g),
    flightTime: (2 * vy) / g,
    vx,
    vy,
  }
}

// --- Circular motion -----------------------------------------------------------

export function circularMotion({ r, v }) {
  const omega = v / r
  return {
    omega,
    rpm: (omega * 60) / (2 * PI),
    period: (2 * PI) / omega,
    centripetal: (v * v) / r,
  }
}

// --- Single-degree-of-freedom vibration (mass m, stiffness k, damping c) -------

export function vibration({ m, k, c = 0 }) {
  const wn = Math.sqrt(k / m)
  const zeta = c / (2 * Math.sqrt(k * m))
  const out = {
    wn,
    fn: wn / (2 * PI),
    zeta,
    period: (2 * PI) / wn,
  }
  if (zeta < 1) {
    out.wd = wn * Math.sqrt(1 - zeta * zeta) // damped natural frequency
    out.logDecrement = (2 * PI * zeta) / Math.sqrt(1 - zeta * zeta)
  }
  return out
}

// --- Work, energy, power --------------------------------------------------------

export function energy({ m, v, h }) {
  return {
    kinetic: 0.5 * m * v * v,
    potential: m * G * h,
  }
}

// --- Collisions (1D, two bodies) -------------------------------------------------
// e = 1 elastic, e = 0 perfectly inelastic.

export function collision({ m1, v1, m2, v2, e }) {
  const M = m1 + m2
  const p = m1 * v1 + m2 * v2
  const v1f = (p - m2 * e * (v1 - v2)) / M
  const v2f = v1f + e * (v1 - v2)
  const keBefore = 0.5 * m1 * v1 * v1 + 0.5 * m2 * v2 * v2
  const keAfter = 0.5 * m1 * v1f * v1f + 0.5 * m2 * v2f * v2f
  return { v1f, v2f, lostEnergy: keBefore - keAfter }
}

// --- Incline with friction ---------------------------------------------------------

// Block on an incline. Returns whether it slides and its acceleration down
// the slope. thetaDeg is the incline angle, muS and muK the friction coefficients.
export function inclineBlock({ thetaDeg, muS, muK, g = G }) {
  const th = (thetaDeg * PI) / 180
  const slides = Math.tan(th) > muS
  const a = slides ? g * (Math.sin(th) - muK * Math.cos(th)) : 0
  return {
    slides,
    angleOfRepose: (Math.atan(muS) * 180) / PI,
    acceleration: a,
  }
}

// Rolling without slipping down an incline. inertiaFactor = I / (m r^2):
// solid cylinder 1/2, solid sphere 2/5, thin hoop 1.
export function rollingDownIncline({ thetaDeg, inertiaFactor, g = G }) {
  const th = (thetaDeg * PI) / 180
  return { acceleration: (g * Math.sin(th)) / (1 + inertiaFactor) }
}

// --- Rotation ------------------------------------------------------------------------

// Moment of inertia about the centroidal axis for common shapes (kg m^2).
export function inertiaSolidCylinder({ m, r }) {
  return 0.5 * m * r * r
}
export function inertiaSolidSphere({ m, r }) {
  return 0.4 * m * r * r
}
export function inertiaThinRod({ m, L }) {
  return (m * L * L) / 12
}
export function inertiaRodAboutEnd({ m, L }) {
  return (m * L * L) / 3
}
