// Measurement: strain-gauge bridges, Hooke's law, and root-sum-square uncertainty.
// Strain is dimensionless; the tab converts from microstrain.

// Bridge output Vout = Vex GF ε f (V). f = 1/4, 1/2 or 1 for quarter, half or full bridge.
export function bridgeOutput({ Vex, GF, strain, f }) {
  return { Vout: Vex * GF * strain * f }
}

// Inverse: ε = Vout / (Vex GF f).
export function bridgeStrain({ Vout, Vex, GF, f }) {
  return { strain: Vout / (Vex * GF * f) }
}

// Hooke's law σ = E ε (Pa, with E in Pa).
export function hookeStress({ E, strain }) {
  return { stress: E * strain }
}

// δf = √[Σ (∂f/∂xi · δi)²]. Partials by central difference, relative step 1e-6.
export function propagate(f, values, deltas) {
  let sum = 0
  values.forEach((x, i) => {
    const h = 1e-6 * (Math.abs(x) || 1)
    const hi = values.slice()
    const lo = values.slice()
    hi[i] = x + h
    lo[i] = x - h
    const partial = (f(hi) - f(lo)) / (2 * h)
    sum += (partial * deltas[i]) ** 2
  })
  return { value: f(values), delta: Math.sqrt(sum) }
}
