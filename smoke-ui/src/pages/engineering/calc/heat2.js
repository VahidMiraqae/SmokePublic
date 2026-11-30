// Heat transfer, second set: natural and forced convection correlations, film
// condensation, nucleate pool boiling, effectiveness-NTU, semi-infinite solid and
// coaxial disk view factor. SI units throughout (W, m, K, W/(m K)).

import { G } from './dynamics.js'
import { PI } from './statics.js'
import { erf } from './special.js'

// Rayleigh number, beta = 1 / T_film, T_film = (Ts + Tinf) / 2 in K. Ts, Tinf in degC.
// Ra = g beta (Ts - Tinf) Lc^3 / (nu alpha)
function rayleigh({ Ts, Tinf, Lc, nu, alpha }) {
  const Tfilm = (Ts + Tinf) / 2 + 273.15
  return (G * (Ts - Tinf) * Lc ** 3) / (Tfilm * nu * alpha)
}

// Churchill-Chu: Nu = {c0 + 0.387 Ra^(1/6) / [1 + (cPr / Pr)^(9/16)]^(8/27)}^2
function churchillChu(Ra, Pr, c0, cPr) {
  const denom = Math.pow(1 + Math.pow(cPr / Pr, 9 / 16), 8 / 27)
  return Math.pow(c0 + (0.387 * Math.pow(Ra, 1 / 6)) / denom, 2)
}

// Natural convection, isothermal vertical plate of height L. h = Nu k / L.
export function naturalVerticalPlate({ Ts, Tinf, L, k, nu, alpha, Pr }) {
  const Ra = rayleigh({ Ts, Tinf, Lc: L, nu, alpha })
  const Nu = churchillChu(Ra, Pr, 0.825, 0.492)
  return { Ra, Nu, h: (Nu * k) / L }
}

// Natural convection, horizontal cylinder of diameter D. h = Nu k / D.
export function naturalHorizontalCylinder({ Ts, Tinf, D, k, nu, alpha, Pr }) {
  const Ra = rayleigh({ Ts, Tinf, Lc: D, nu, alpha })
  const Nu = churchillChu(Ra, Pr, 0.6, 0.559)
  return { Ra, Nu, h: (Nu * k) / D }
}

// Forced convection, average over length L (plate) or diameter D (cylinder, geometry 'cylinder').
// Re = rho U L / mu. Plate: Nu = 0.664 Re^(1/2) Pr^(1/3) below Re 5e5; (0.037 Re^(4/5) - 871) Pr^(1/3) above.
// Cylinder (Churchill-Bernstein): Nu = 0.3 + [0.62 Re^(1/2) Pr^(1/3) / (1 + (0.4/Pr)^(2/3))^(1/4)] [1 + (Re/282000)^(5/8)]^(4/5)
export function forcedExternal({ geometry, U, L, rho, mu, k, Pr }) {
  const Re = (rho * U * L) / mu
  const Pr13 = Math.cbrt(Pr)
  let Nu
  if (geometry === 'plate') {
    Nu = Re < 5e5 ? 0.664 * Math.sqrt(Re) * Pr13 : (0.037 * Math.pow(Re, 0.8) - 871) * Pr13
  } else {
    const top = 0.62 * Math.sqrt(Re) * Pr13
    const bottom = Math.pow(1 + Math.pow(0.4 / Pr, 2 / 3), 0.25)
    Nu = 0.3 + (top / bottom) * Math.pow(1 + Math.pow(Re / 282000, 5 / 8), 0.8)
  }
  return { Re, Nu, h: (Nu * k) / L }
}

// Nusselt laminar film condensation on a vertical plate. h'fg = hfg + 0.68 cp dT.
// h = 0.943 [g rho_l (rho_l - rho_v) h'fg k_l^3 / (mu_l L dT)]^(1/4)
export function filmCondensation({ rhoL, rhoV, muL, kL, hfg, cpL, L, dT }) {
  const hfgPrime = hfg + 0.68 * cpL * dT
  const h = 0.943 * Math.pow((G * rhoL * (rhoL - rhoV) * hfgPrime * Math.pow(kL, 3)) / (muL * L * dT), 0.25)
  return { hfgPrime, h }
}

// Rohsenow nucleate pool boiling. q = mu_l h_fg [g (rho_l - rho_v) / sigma]^(1/2) [cp dTe / (Csf h_fg Pr^n)]^3
// n = 1.0 for water, 1.7 for other fluids. h = q / dTe.
export function poolBoilingRohsenow({ muL, hfg, rhoL, rhoV, sigma, cpL, PrL, dTe, Csf = 0.013, n = 1.0 }) {
  const q =
    muL * hfg * Math.sqrt((G * (rhoL - rhoV)) / sigma) * Math.pow((cpL * dTe) / (Csf * hfg * Math.pow(PrL, n)), 3)
  return { q, h: q / dTe }
}

// Effectiveness-NTU. Cr = Cmin / Cmax, NTU = UA / Cmin, Q = eps Cmin (Th,in - Tc,in).
// Counterflow: eps = [1 - exp(-NTU (1 - Cr))] / [1 - Cr exp(-NTU (1 - Cr))]; NTU / (1 + NTU) at Cr = 1.
// Parallel: eps = [1 - exp(-NTU (1 + Cr))] / (1 + Cr)
export function effectivenessNTU({ UA, Cmin, Cmax, arrangement, ThIn, TcIn }) {
  const Cr = Cmin / Cmax
  const NTU = UA / Cmin
  let eps
  if (arrangement === 'parallel') {
    eps = (1 - Math.exp(-NTU * (1 + Cr))) / (1 + Cr)
  } else if (Math.abs(1 - Cr) < 1e-9) {
    eps = NTU / (1 + NTU)
  } else {
    const E = Math.exp(-NTU * (1 - Cr))
    eps = (1 - E) / (1 - Cr * E)
  }
  return { Cr, NTU, eps, Q: eps * Cmin * (ThIn - TcIn) }
}

// Semi-infinite solid, surface held at Ts, initial temperature Ti.
// T(x,t) = Ts + (Ti - Ts) erf(x / (2 sqrt(alpha t)))
// q'' = k (Ti - Ts) / sqrt(pi alpha t), positive when the solid is hotter than the surface.
export function semiInfiniteSolid({ alpha, k, t, x, Ti, Ts }) {
  const T = Ts + (Ti - Ts) * erf(x / (2 * Math.sqrt(alpha * t)))
  const qs = (k * (Ti - Ts)) / Math.sqrt(PI * alpha * t)
  return { T, qs }
}

// View factor F12 between coaxial parallel disks of radii r1, r2 and separation L.
// R1 = r1/L, R2 = r2/L, S = 1 + (1 + R2^2) / R1^2, F12 = 0.5 [S - sqrt(S^2 - 4 (r2/r1)^2)]
export function coaxialDisks({ r1, r2, L }) {
  const R1 = r1 / L
  const R2 = r2 / L
  const S = 1 + (1 + R2 * R2) / (R1 * R1)
  const ratio = r2 / r1
  return { F12: 0.5 * (S - Math.sqrt(S * S - 4 * ratio * ratio)) }
}
