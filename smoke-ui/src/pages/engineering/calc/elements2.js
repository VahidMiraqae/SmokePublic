// Machine elements, part B. SI units (N, m, Pa) unless noted.

// Disk clutch or brake. Friction torque for uniform pressure and for uniform wear,
// and the axial force needed for a given torque T.
export function diskClutch({ ro, ri, F, mu, n, T }) {
  // Uniform pressure: T = n mu F (2/3)(ro^3 - ri^3)/(ro^2 - ri^2)
  const rP = ((2 / 3) * (ro ** 3 - ri ** 3)) / (ro ** 2 - ri ** 2)
  // Uniform wear: T = n mu F (ro + ri)/2
  const rW = (ro + ri) / 2
  const torque = (r) => n * mu * F * r
  const force = (r) => T / (n * mu * r)
  return {
    pressureTorque: torque(rP),
    wearTorque: torque(rW),
    pressureForce: force(rP),
    wearForce: force(rW),
  }
}

// Fillet weld. Throat t = 0.707 h; F = n 0.707 h l tau.
export function filletWeld({ h, l, n, tau }) {
  const throat = 0.707 * h
  const perWeld = throat * l * tau
  return { throat, perWeld, F: n * perWeld }
}

// Riveted joint. Capacity is the smallest of shear, bearing and tearing.
export function rivetedJoint({ d, n, t, w, tauA, sigmaB, sigmaT }) {
  const shear = n * (Math.PI * d ** 2) / 4 * tauA
  const bearing = n * d * t * sigmaB
  const tear = (w - n * d) * t * sigmaT
  const modes = { shear, bearing, tear }
  const governing = Object.keys(modes).reduce((a, b) => (modes[b] < modes[a] ? b : a))
  return { shear, bearing, tear, capacity: modes[governing], governing }
}

// Bolted joint under external load. C = kb/(kb + km); Pb = C P + Fi; Fm = Fi - (1 - C) P;
// Psep = Fi/(1 - C); separation is reported when P >= Psep.
export function boltedJoint({ kb, km, Fi, P }) {
  const C = kb / (kb + km)
  const Pb = C * P + Fi
  const Fm = Fi - (1 - C) * P
  const Psep = Fi / (1 - C)
  return { C, Pb, Fm, Psep, separates: P >= Psep }
}

// Gear tooth bending stress (Lewis). Y = 0.484 - 2.87/N is an approximate
// 20 deg full-depth form factor. sigma = Wt/(F m Y) with F and m in mm, result in MPa.
// Give either Wt (N) or T (N m) with d (m), where Wt = 2T/d.
export function lewisStress({ Wt, T, d, F, m, N }) {
  const force = Wt ?? (2 * T) / d
  const Y = 0.484 - 2.87 / N
  const sigma = force / (F * m * Y)
  return { Wt: force, Y, sigma }
}

// Torsion spring. C = D/d; Ki = (4C^2 - C - 1)/(4C(C - 1)); sigma = Ki 32 M/(pi d^3);
// k = E d^4/(64 D N) in N m/rad; deflection = M/k in degrees.
export function torsionSpring({ d, D, N, E, M }) {
  const C = D / d
  const Ki = (4 * C ** 2 - C - 1) / (4 * C * (C - 1))
  const sigma = (Ki * 32 * M) / (Math.PI * d ** 3)
  const k = (E * d ** 4) / (64 * D * N)
  const deflectionDeg = ((M / k) * 180) / Math.PI
  return { C, Ki, sigma, k, deflectionDeg }
}

// Leaf spring, constant-thickness cantilever with end load.
// sigma = 6 F L/(b h^2); delta = 4 F L^3/(E b h^3); k = F/delta.
export function leafSpring({ L, b, h, E, F }) {
  const sigma = (6 * F * L) / (b * h ** 2)
  const delta = (4 * F * L ** 3) / (E * b * h ** 3)
  const k = F / delta
  return { sigma, delta, k }
}
