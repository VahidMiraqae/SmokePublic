// Wheel-step helpers shared by the parameter form and the speed slider.

// Standard module series (ISO 54 preferred values)
const MODULES = [0.5, 0.6, 0.8, 1, 1.25, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10, 12, 16, 20, 25, 32, 40, 50]

// Speed changes finer at low rpm and coarser at high rpm: [upper bound, step]
export const SPEED_BANDS = [[10, 0.5], [50, 1], [200, 5], [Infinity, 10]]

export const snapTo = (x, grid) => parseFloat((Math.round(x / grid) * grid).toFixed(6))

// Step size depends on the magnitude of v (bands are [upper bound, step])
export function bandWheel(v, dir, bands) {
  const probe = dir > 0 ? v : v - 1e-9
  const step = (bands.find(([upTo]) => probe < upTo) ?? bands[bands.length - 1])[1]
  return snapTo(v + dir * step, step)
}

// Move to the neighbouring standard module
export function moduleWheel(v, dir) {
  if (dir > 0) return MODULES.find((x) => x > v + 1e-9) ?? v
  const below = MODULES.filter((x) => x < v - 1e-9)
  return below.length ? below[below.length - 1] : v
}
