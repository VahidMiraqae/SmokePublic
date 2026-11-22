// Power cycles, psychrometrics, combustion, compressible flow and turbomachinery.
// Pressures in kPa unless a name says Pa. Temperatures in °C unless a name says K.

// --- Rankine cycle (ideal) ----------------------------------------------------------

// w_p = v_f (P_b - P_c); h2 = h1 + w_p; w_t = h3 - h4; q_in = h3 - h2; w_net = w_t - w_p.
export function rankine({ Pc, Pb, vf = 0.00101, h1, h3, h4 }) {
  const wp = vf * (Pb - Pc)
  const h2 = h1 + wp
  const wt = h3 - h4
  const qin = h3 - h2
  const wnet = wt - wp
  return {
    wp,
    h2,
    wt,
    qin,
    wnet,
    eta: wnet / qin,
    backWorkRatio: wp / wt,
    steamRate: 3600 / wnet,
  }
}

// --- Vapour-compression refrigeration -----------------------------------------------

// h4 = h3; q_L = h1 - h4; w = h2 - h1; COP_R = q_L / w; COP_HP = (h2 - h3) / w.
export function vaporCompression({ h1, h2, h3, Q }) {
  const h4 = h3
  const qL = h1 - h4
  const w = h2 - h1
  const mdot = Q / qL
  return {
    qL,
    w,
    copR: qL / w,
    copHP: (h2 - h3) / w,
    mdot,
    power: mdot * w,
  }
}

// --- Psychrometrics -------------------------------------------------------------------

// p_sat = 610.94 exp(17.625 T / (T + 243.04)) Pa, T in °C.
export function satPressure({ T }) {
  return 610.94 * Math.exp((17.625 * T) / (T + 243.04))
}

// Humidity state from dry-bulb T (°C), relative humidity phi (%) and total pressure P (kPa).
export function psychrometrics({ T, phi, P = 101.325 }) {
  const pSat = satPressure({ T })
  const pv = (phi / 100) * pSat // Pa
  const Pa = P * 1000
  const W = (0.622 * pv) / (Pa - pv) // kg water / kg dry air
  const g = Math.log(pv / 610.94)
  const Tdp = (243.04 * g) / (17.625 - g) // dew point, °C
  const h = 1.006 * T + W * (2501 + 1.86 * T) // kJ/kg dry air
  const v = (0.287042 * (T + 273.15) * (1 + 1.6078 * W)) / P // m³/kg dry air
  return { pSat, pv, W, Tdp, h, v }
}

// --- Combustion (complete, stoichiometric, per mole of fuel CxHy) ------------------------

// O2 = x + y/4; air = 4.76 O2; A/F = air x 28.97 / (12x + y); N2 = 3.76 O2.
export function combustion({ x, y, excess = 0 }) {
  const O2 = x + y / 4
  const airMoles = 4.76 * O2
  const AFst = (airMoles * 28.97) / (12 * x + y)
  const f = 1 + excess / 100
  return {
    O2,
    airMoles,
    AFst,
    AFact: f * AFst,
    phi: 1 / f,
    CO2: x,
    H2O: y / 2,
    N2: 3.76 * O2,
  }
}

// --- Compressible flow, ideal gas ----------------------------------------------------------

// Isentropic ratios at Mach M for ratio of specific heats g.
export function isentropic({ M, g = 1.4 }) {
  const T0T = 1 + ((g - 1) / 2) * M * M
  return {
    T0T,
    p0p: Math.pow(T0T, g / (g - 1)),
    rho0rho: Math.pow(T0T, 1 / (g - 1)),
    AAstar: (1 / M) * Math.pow((2 / (g + 1)) * T0T, (g + 1) / (2 * (g - 1))),
  }
}

// Normal shock with upstream Mach M1 >= 1.
export function normalShock({ M1, g = 1.4 }) {
  const M1s = M1 * M1
  const p = 1 + (2 * g * (M1s - 1)) / (g + 1) // p2/p1
  return {
    M2: Math.sqrt((1 + ((g - 1) / 2) * M1s) / (g * M1s - (g - 1) / 2)),
    p2p1: p,
    T2T1: (p * (2 + (g - 1) * M1s)) / ((g + 1) * M1s),
    rho2rho1: ((g + 1) * M1s) / ((g - 1) * M1s + 2),
  }
}

// Mach number for a given area ratio A/A* by bisection. supersonic = false gives the subsonic root.
export function machFromArea({ AAstar, g = 1.4, supersonic = false }) {
  if (!(AAstar >= 1)) throw new Error('A/A* must be 1 or more.')
  let lo = supersonic ? 1 : 1e-9
  let hi = supersonic ? 50 : 1 - 1e-12
  // A/A* falls as M rises on the subsonic branch and rises on the supersonic branch.
  for (let i = 0; i < 200; i++) {
    const mid = 0.5 * (lo + hi)
    const a = isentropic({ M: mid, g }).AAstar
    const moveUp = supersonic ? a < AAstar : a > AAstar // the root lies above mid
    if (moveUp) lo = mid
    else hi = mid
  }
  return 0.5 * (lo + hi)
}

// --- Turbomachinery ---------------------------------------------------------------------

// Euler turbine equation: w = U2 c_t2 - U1 c_t1 (m²/s²); power = mdot w (W).
export function eulerWork({ U1, ct1, U2, ct2, mdot }) {
  const w = U2 * ct2 - U1 * ct1
  return { w, power: mdot * w }
}

// Affinity laws: Q ∝ N D³, H ∝ N² D², P ∝ N³ D⁵.
export function affinity({ Q1, H1, P1, N1, N2, D1, D2 }) {
  const nr = N2 / N1
  const dr = D2 / D1
  return {
    Q2: Q1 * nr * dr ** 3,
    H2: H1 * nr ** 2 * dr ** 2,
    P2: P1 * nr ** 3 * dr ** 5,
  }
}
