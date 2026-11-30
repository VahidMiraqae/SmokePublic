// Fluid mechanics: hydrostatics, Reynolds number, pipe friction, orifice flow,
// drag and pump power. SI units throughout (Pa, m, s, kg, N, W).

import { PI } from './statics.js'
import { G } from './dynamics.js'

// Gauge or absolute pressure at depth h below a free surface.
export function hydrostatic({ rho, h, P0 = 0 }) {
  return { P: P0 + rho * G * h }
}

// Reynolds number and regime for a pipe of diameter D.
// Regime boundaries are the usual engineering values: laminar < 2300, turbulent > 4000.
export function reynolds({ rho, v, D, mu }) {
  const Re = (rho * v * D) / mu
  const regime = Re < 2300 ? 'laminar' : Re > 4000 ? 'turbulent' : 'transitional'
  return { Re, regime }
}

// Darcy friction factor. Laminar: 64/Re. Turbulent: Swamee-Jain explicit
// approximation to Colebrook (valid for Re >= 5000, 1e-6 <= eps/D <= 1e-2).
export function frictionFactor({ Re, eps, D }) {
  if (Re < 2300) return 64 / Re
  const rel = eps / D
  const term = rel / 3.7 + 5.74 / Math.pow(Re, 0.9)
  return 0.25 / Math.pow(Math.log10(term), 2)
}

// Head loss, pressure drop and velocity for a pipe run with Darcy-Weisbach.
// Flow Q (m^3/s) is given; the velocity is derived from it.
export function pipeFlow({ Q, D, L, rho, mu, eps }) {
  const A = (PI * D * D) / 4
  const v = Q / A
  const { Re, regime } = reynolds({ rho, v, D, mu })
  const f = frictionFactor({ Re, eps, D })
  const hf = (f * (L / D) * v * v) / (2 * G)
  return {
    v,
    Re,
    regime,
    f,
    headLoss: hf,
    pressureDrop: rho * G * hf,
  }
}

// Flow rate through an orifice or venturi with a pressure difference dP,
// upstream pipe diameter D1 and throat diameter D2. Cd is the discharge coefficient.
export function venturiFlow({ dP, rho, D1, D2, Cd = 0.98 }) {
  const A1 = (PI * D1 * D1) / 4
  const A2 = (PI * D2 * D2) / 4
  const Q = (Cd * A2 * Math.sqrt((2 * dP) / (rho * (1 - Math.pow(A2 / A1, 2)))))
  return { Q, v2: Q / A2 }
}

// Hydraulic (pump) power needed to lift flow Q through head H at efficiency eta.
export function pumpPower({ rho, Q, H, eta }) {
  const hydraulic = rho * G * Q * H
  return { hydraulic, shaft: hydraulic / eta }
}

// Aerodynamic or hydrodynamic drag force.
export function drag({ rho, v, Cd, A }) {
  return { F: 0.5 * rho * v * v * Cd * A }
}

// Terminal velocity of a body falling through a fluid (drag = weight - buoyancy).
export function terminalVelocity({ m, rhoFluid, Cd, A, rhoBody }) {
  const weight = m * G
  const buoyancy = rhoFluid * G * (m / rhoBody)
  const net = weight - buoyancy
  return { v: Math.sqrt((2 * net) / (rhoFluid * Cd * A)) }
}
