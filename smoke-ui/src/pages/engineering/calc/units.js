// Unit conversion for common engineering quantities. Every factor converts a
// unit to the SI base unit of its category. Temperature is handled separately
// because it has offsets.

export const CATEGORIES = {
  length: { base: 'm', units: { m: 1, mm: 1e-3, cm: 1e-2, km: 1e3, in: 0.0254, ft: 0.3048, mil: 2.54e-5 } },
  mass: { base: 'kg', units: { kg: 1, g: 1e-3, t: 1e3, lb: 0.45359237, oz: 0.028349523125 } },
  force: { base: 'N', units: { N: 1, kN: 1e3, MN: 1e6, lbf: 4.4482216152605, kgf: 9.80665 } },
  pressure: {
    base: 'Pa',
    units: { Pa: 1, kPa: 1e3, MPa: 1e6, GPa: 1e9, bar: 1e5, atm: 101325, psi: 6894.757293168, ksi: 6894757.293168 },
  },
  energy: { base: 'J', units: { J: 1, kJ: 1e3, cal: 4.184, kcal: 4184, Wh: 3600, BTU: 1055.05585262, ftlbf: 1.3558179483314 } },
  power: { base: 'W', units: { W: 1, kW: 1e3, MW: 1e6, hp: 745.6998715822702, BTUph: 0.29307107 } },
  torque: { base: 'N m', units: { 'N m': 1, 'kN m': 1e3, 'lbf ft': 1.3558179483314, 'lbf in': 0.11298482902762 } },
}

// Convert a value between two units of the same category.
export function convert({ category, value, from, to }) {
  const table = CATEGORIES[category]
  if (!table) throw new Error(`Unknown category: ${category}`)
  const f = table.units[from]
  const t = table.units[to]
  if (f === undefined || t === undefined) throw new Error('Unknown unit')
  return (value * f) / t
}

const toKelvin = {
  C: (v) => v + 273.15,
  F: (v) => ((v - 32) * 5) / 9 + 273.15,
  K: (v) => v,
}
const fromKelvin = {
  C: (k) => k - 273.15,
  F: (k) => ((k - 273.15) * 9) / 5 + 32,
  K: (k) => k,
}

// Convert a temperature between C, F and K.
export function convertTemperature({ value, from, to }) {
  return fromKelvin[to](toKelvin[from](value))
}
