// Fluid mechanics, second set: minor losses, parallel pipes, open channel flow,
// lift and drag, flat-plate boundary layer. SI units throughout.

import { PI } from './statics.js'
import { G } from './dynamics.js'
import { frictionFactor } from './fluids.js'

// Sudden expansion loss coefficient, based on the upstream velocity: K = (1 - A1/A2)^2.
export function suddenExpansionK({ D1, D2 }) {
  const ratio = (D1 * D1) / (D2 * D2) // A1 / A2
  return { K: Math.pow(1 - ratio, 2) }
}

// Minor loss: v = Q/A, hm = K v^2 / (2 g), dP = rho g hm. Handbook K values are typical only.
export function minorLoss({ Q, D, K, rho }) {
  const A = (PI * D * D) / 4
  const v = Q / A
  const hm = (K * v * v) / (2 * G)
  return { v, hm, dP: rho * G * hm }
}

// Flow through one pipe for a given head loss h: iterate v = sqrt(2 g h D / (f L)).
// f comes from frictionFactor at Re = rho v D / mu, starting from f = 0.02.
function pipeVelocityForHead({ h, L, D, eps, rho, mu }) {
  let f = 0.02
  let v = Math.sqrt((2 * G * h * D) / (f * L))
  for (let i = 0; i < 200; i++) {
    const Re = (rho * v * D) / mu
    f = frictionFactor({ Re, eps, D })
    const vNew = Math.sqrt((2 * G * h * D) / (f * L))
    const converged = Math.abs(vNew - v) <= 1e-10 * Math.max(vNew, 1e-30)
    v = vNew
    if (converged) break
  }
  return v
}

// Two pipes in parallel with the same head loss h. Bisection on h so that Q1(h) + Q2(h) = Q.
export function parallelPipes({ Q, L1, L2, D1, D2, eps, rho, mu }) {
  const A1 = (PI * D1 * D1) / 4
  const A2 = (PI * D2 * D2) / 4
  const flows = (h) => {
    const v1 = pipeVelocityForHead({ h, L: L1, D: D1, eps, rho, mu })
    const v2 = pipeVelocityForHead({ h, L: L2, D: D2, eps, rho, mu })
    return { v1, v2, Q1: A1 * v1, Q2: A2 * v2 }
  }
  let lo = 1e-9
  let hi = 1e4
  for (let i = 0; i < 200; i++) {
    const mid = 0.5 * (lo + hi)
    const s = flows(mid)
    if (s.Q1 + s.Q2 > Q) hi = mid
    else lo = mid
    if (hi - lo <= 1e-12 * hi) break
  }
  const h = 0.5 * (lo + hi)
  const s = flows(h)
  return { h, Q1: s.Q1, Q2: s.Q2, v1: s.v1, v2: s.v2 }
}

// Wide rectangular channel, Manning equation Q = (1/n) A R^(2/3) S^(1/2), A = b y, R = A / (b + 2 y).
function manningQ({ b, S, n, y }) {
  const A = b * y
  const R = A / (b + 2 * y)
  return (1 / n) * A * Math.pow(R, 2 / 3) * Math.sqrt(S)
}

// Normal depth by bisection on Q(y); Froude number and critical depth yc = (q^2 / g)^(1/3).
export function normalDepth({ b, S, n, Q }) {
  let lo = 1e-9
  let hi = 1e3
  for (let i = 0; i < 300; i++) {
    const mid = 0.5 * (lo + hi)
    if (manningQ({ b, S, n, y: mid }) > Q) hi = mid
    else lo = mid
    if (hi - lo <= 1e-13 * hi) break
  }
  const y = 0.5 * (lo + hi)
  const A = b * y
  const V = Q / A
  const q = Q / b
  return {
    y,
    V,
    Fr: V / Math.sqrt(G * y),
    yc: Math.pow((q * q) / G, 1 / 3),
    Qcheck: manningQ({ b, S, n, y }),
  }
}

// Lift and drag: F = 0.5 rho v^2 C A; L/D = C_L / C_D.
export function liftDrag({ rho, v, A, CL, CD }) {
  const q = 0.5 * rho * v * v
  return { FL: q * CL * A, FD: q * CD * A, LD: CL / CD }
}

// Laminar and turbulent flat plate: local delta and Cf at x, average Cf over L, drag per unit width (one side).
export function flatPlateBoundary({ U, rho, mu, x, L }) {
  const Rex = (rho * U * x) / mu
  const ReL = (rho * U * L) / mu
  const laminarX = Rex < 5e5
  const delta = laminarX ? (5 * x) / Math.sqrt(Rex) : (0.37 * x) / Math.pow(Rex, 1 / 5)
  const CfX = laminarX ? 1.328 / Math.sqrt(Rex) : 0.074 / Math.pow(Rex, 1 / 5)
  const CfAvg = ReL < 5e5 ? 1.328 / Math.sqrt(ReL) : 0.074 / Math.pow(ReL, 1 / 5)
  return {
    Rex,
    ReL,
    delta,
    CfX,
    CfAvg,
    drag: 0.5 * rho * U * U * CfAvg * L,
    regime: laminarX ? 'laminar' : 'turbulent',
  }
}
