// Mechanisms: four-bar linkage, slider-crank, cam rise, planetary gear train and
// planar 2-link arm. Lengths in m, angles in deg (names ending in Deg), speeds in rad/s
// unless the name says rpm.

import { PI } from './statics.js'

const DEG = PI / 180

// --- Four-bar linkage ---------------------------------------------------------------

// Grashof class for links a (crank), b (coupler), c (follower), d (ground).
// grashof = 1 if s + l <= p + q. kind: 0 not Grashof, 1 double-crank (ground shortest),
// 2 crank-rocker (crank or follower shortest), 3 double-rocker (coupler shortest).
export function grashof({ a, b, c, d }) {
  const links = [a, b, c, d]
  const s = Math.min(...links)
  const l = Math.max(...links)
  const [p, q] = links.filter((_, i) => i !== links.indexOf(s) && i !== links.lastIndexOf(l)).sort((x, y) => x - y)
  const isGrashof = s + l <= p + q ? 1 : 0
  let kind = 0
  if (isGrashof) {
    if (d === s) kind = 1
    else if (a === s || c === s) kind = 2
    else kind = 3
  }
  return { grashof: isGrashof, kind }
}

// Four-bar position. O2 = (0, 0) ground pivot of the crank, O4 = (d, 0) of the follower,
// A = a (cos th, sin th), B on circle (A, b) and circle (O4, c).
// branch = 1 (open): B left of the directed line A -> O4; branch = -1 (crossed): right.
// Returns NaN angles when the circles do not meet.
export function fourBar({ a, b, c, d, thetaDeg, branch = 1 }) {
  const th = thetaDeg * DEG
  const Ax = a * Math.cos(th)
  const Ay = a * Math.sin(th)
  const ex = d - Ax // A -> O4
  const ey = -Ay
  const D = Math.hypot(ex, ey)
  if (!(D > 0)) return { reachable: 0, theta3Deg: NaN, theta4Deg: NaN }
  const x = (b * b - c * c + D * D) / (2 * D) // distance from A along A -> O4
  const h2 = b * b - x * x
  if (!(h2 >= 0)) return { reachable: 0, theta3Deg: NaN, theta4Deg: NaN }
  const h = Math.sqrt(h2)
  const ux = ex / D
  const uy = ey / D
  const sg = branch < 0 ? -1 : 1
  const Bx = Ax + x * ux - sg * h * uy // + h * (-uy, ux): left of A -> O4
  const By = Ay + x * uy + sg * h * ux
  return {
    reachable: 1,
    theta3Deg: Math.atan2(By - Ay, Bx - Ax) / DEG, // coupler angle, B - A
    theta4Deg: Math.atan2(By, Bx - d) / DEG, // follower angle, B - O4
    ax: Ax,
    ay: Ay,
    bx: Bx,
    by: By,
  }
}

// --- Slider-crank --------------------------------------------------------------------

// Piston position x from the crank centre, with r crank radius, l rod length (l > r).
// s = sqrt(l^2 - r^2 sin^2 th), x = r cos th + s.
// dx/dth = -r sin th - r^2 sin th cos th / s.
// d2x/dth2 = -r cos th - r^2 cos 2th / s - r^4 sin^2 th cos^2 th / s^3 (analytic, from
//   d/dth (r^2 sin th cos th / s) with f' = r^2 cos 2th and s' = -f / s).
// v = dx/dth * omega, acc = d2x/dth2 * omega^2 (constant omega).
export function sliderCrank({ r, l, thetaDeg, omega }) {
  const th = thetaDeg * DEG
  const sn = Math.sin(th)
  const cs = Math.cos(th)
  const s = Math.sqrt(l * l - r * r * sn * sn)
  const x = r * cs + s
  const dxdth = -r * sn - (r * r * sn * cs) / s
  const d2xdth2 = -r * cs - (r * r * Math.cos(2 * th)) / s - (r ** 4 * sn * sn * cs * cs) / s ** 3
  return { x, v: dxdth * omega, acc: d2xdth2 * omega * omega }
}

// --- Cam follower rise ---------------------------------------------------------------

// Rise h, rise angle beta (deg), cam speed omega (rad/s), angle th within the rise (deg).
// Simple harmonic: s = (h/2)(1 - cos(pi th/beta)).
export function camSHM({ h, betaDeg, omega, thetaDeg }) {
  const beta = betaDeg * DEG
  const th = thetaDeg * DEG
  const x = (PI * th) / beta
  return {
    s: (h / 2) * (1 - Math.cos(x)),
    v: ((h * PI * omega) / (2 * beta)) * Math.sin(x),
    acc: ((h * PI * PI * omega * omega) / (2 * beta * beta)) * Math.cos(x),
  }
}

// Cycloidal: s = h(th/beta - sin(2 pi th/beta)/(2 pi)).
export function camCycloidal({ h, betaDeg, omega, thetaDeg }) {
  const beta = betaDeg * DEG
  const th = thetaDeg * DEG
  const x = (2 * PI * th) / beta
  return {
    s: h * (th / beta - Math.sin(x) / (2 * PI)),
    v: ((h * omega) / beta) * (1 - Math.cos(x)),
    acc: ((2 * PI * h * omega * omega) / (beta * beta)) * Math.sin(x),
  }
}

// --- Planetary gear train (Willis) ---------------------------------------------------

// Sun NS, ring NR (teeth), speeds in rpm. Carrier: wC = (NS wS + NR wR) / (NS + NR).
// Planet teeth NP = (NR - NS) / 2; planetInt = 1 when that is a whole number.
// ratio = wC / wS (NaN when wS = 0).
export function planetary({ NS, NR, wS, wR }) {
  const wC = (NS * wS + NR * wR) / (NS + NR)
  const NP = (NR - NS) / 2
  return {
    wC,
    NP,
    planetInt: Number.isInteger(NP) ? 1 : 0,
    ratio: wS !== 0 ? wC / wS : NaN,
  }
}

// --- Planar 2-link arm ---------------------------------------------------------------

// Forward kinematics: x = L1 cos th1 + L2 cos(th1 + th2), y = L1 sin th1 + L2 sin(th1 + th2).
export function arm2FK({ L1, L2, theta1Deg, theta2Deg }) {
  const t1 = theta1Deg * DEG
  const t12 = (theta1Deg + theta2Deg) * DEG
  return {
    x: L1 * Math.cos(t1) + L2 * Math.cos(t12),
    y: L1 * Math.sin(t1) + L2 * Math.sin(t12),
  }
}

// Jacobian J = [[-L1 s1 - L2 s12, -L2 s12], [L1 c1 + L2 c12, L2 c12]].
// det J = L1 L2 sin th2; zero means the arm is singular (straight or folded).
export function arm2Jacobian({ L1, L2, theta1Deg, theta2Deg }) {
  const t1 = theta1Deg * DEG
  const t12 = (theta1Deg + theta2Deg) * DEG
  const s1 = Math.sin(t1)
  const c1 = Math.cos(t1)
  const s12 = Math.sin(t12)
  const c12 = Math.cos(t12)
  const j11 = -L1 * s1 - L2 * s12
  const j12 = -L2 * s12
  const j21 = L1 * c1 + L2 * c12
  const j22 = L2 * c12
  return { j11, j12, j21, j22, det: j11 * j22 - j12 * j21 }
}

// Inverse kinematics for target (x, y). elbow = 1 gives th2 = +acos(c2), -1 gives -acos(c2).
// c2 = (x^2 + y^2 - L1^2 - L2^2) / (2 L1 L2); unreachable when |c2| > 1 (angles NaN).
// th1 = atan2(y, x) - atan2(L2 sin th2, L1 + L2 cos th2).
export function arm2IK({ L1, L2, x, y, elbow = 1 }) {
  const c2 = (x * x + y * y - L1 * L1 - L2 * L2) / (2 * L1 * L2)
  if (!(Math.abs(c2) <= 1)) return { reachable: 0, theta1Deg: NaN, theta2Deg: NaN }
  const t2 = (elbow < 0 ? -1 : 1) * Math.acos(c2)
  const t1 = Math.atan2(y, x) - Math.atan2(L2 * Math.sin(t2), L1 + L2 * Math.cos(t2))
  return { reachable: 1, theta1Deg: t1 / DEG, theta2Deg: t2 / DEG }
}
