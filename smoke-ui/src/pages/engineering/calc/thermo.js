// Thermodynamics: ideal gas, gas processes, cycle efficiencies, sensible heat.
// SI units throughout (Pa, m^3, K, J, kg). R_UNIV is the universal gas constant.

export const R_UNIV = 8.314462618 // J/(mol K)

// Ideal gas law. Pass the moles n, or mass m and molar mass M (kg/mol).
export function idealGas({ P, V, T, n, m, M }) {
  const moles = n !== undefined ? n : m / M
  return {
    P: (moles * R_UNIV * T) / V,
    V: (moles * R_UNIV * T) / P,
    T: (P * V) / (moles * R_UNIV),
    n: (P * V) / (R_UNIV * T),
  }
}

// Work done BY the gas during a process from state 1 to state 2 (ideal gas).
// kind: 'isobaric' | 'isothermal' | 'isochoric' | 'polytropic' | 'adiabatic'.
export function gasProcessWork({ kind, P1, V1, V2, n, T1, gamma, expo }) {
  const R = R_UNIV
  switch (kind) {
    case 'isobaric':
      return P1 * (V2 - V1)
    case 'isothermal':
      return n * R * T1 * Math.log(V2 / V1)
    case 'isochoric':
      return 0
    case 'polytropic': {
      // P V^expo = const. Use expo = 1 for isothermal (handled above).
      const P2 = P1 * Math.pow(V1 / V2, expo)
      return (P2 * V2 - P1 * V1) / (1 - expo)
    }
    case 'adiabatic': {
      // Reversible adiabatic, P V^gamma = const.
      const P2 = P1 * Math.pow(V1 / V2, gamma)
      return (P2 * V2 - P1 * V1) / (1 - gamma)
    }
    default:
      throw new Error(`Unknown process: ${kind}`)
  }
}

// Carnot limit and refrigeration/heat-pump COPs for reservoirs at Th > Tc (K).
export function carnot({ Th, Tc }) {
  return {
    efficiency: 1 - Tc / Th,
    copRefrigerator: Tc / (Th - Tc),
    copHeatPump: Th / (Th - Tc),
  }
}

// Ideal Otto cycle efficiency for compression ratio r and gamma.
export function ottoEfficiency({ r, gamma = 1.4 }) {
  return 1 - 1 / Math.pow(r, gamma - 1)
}

// Ideal Brayton (gas turbine) efficiency for pressure ratio rp.
export function braytonEfficiency({ rp, gamma = 1.4 }) {
  return 1 - 1 / Math.pow(rp, (gamma - 1) / gamma)
}

// Sensible heat for a substance with specific heat c (J/(kg K)).
export function sensibleHeat({ m, c, T1, T2 }) {
  return { Q: m * c * (T2 - T1) }
}

// Heat engine thermal efficiency from work out and heat in.
export function engineEfficiency({ Wnet, Qin }) {
  return { efficiency: Wnet / Qin, Qout: Qin - Wnet }
}
