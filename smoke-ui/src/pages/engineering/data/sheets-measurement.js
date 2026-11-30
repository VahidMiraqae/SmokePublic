// Cheat-sheet rows for measurement: strain gauge bridges and uncertainty propagation.
export const SHEET_ADDITIONS = [
  {
    id: 'measurement',
    title: 'Measurement',
    rows: [
      ['Gauge factor', 'GF = (ΔR / R) / ε', 'Metal foil gauges are about 2'],
      ['Bridge output (quarter, half, full)', 'Vout = Vex GF ε f,  f = 1/4, 1/2, 1', 'Vout in V, ε dimensionless'],
      ['Strain from bridge output', 'ε = Vout / (Vex GF f)', ''],
      ['Hooke stress', 'σ = E ε', 'E in Pa'],
      ['Root-sum-square uncertainty', 'δf = √[Σ (∂f/∂xi · δi)²]', 'Independent inputs, small uncertainties'],
      ['Relative uncertainty', 'δf / |f|', ''],
    ],
  },
]
