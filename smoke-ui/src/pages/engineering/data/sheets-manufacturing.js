// Cheat-sheet rows for manufacturing: turning, solidification, welding, sheet bending, capability and GD&T.
export const SHEET_ADDITIONS = [
  {
    id: 'manufacturing',
    title: 'Manufacturing',
    rows: [
      ['Cutting speed (turning)', 'v = π D N / 1000', 'm/min, D in mm, N in rpm'],
      ['Feed rate', 'vf = f N', 'mm/min, f in mm/rev'],
      ['Material removal rate', 'MRR = π D f a_p N', 'mm³/min'],
      ['Cutting power', 'P = k_c f a_p v / 60000', 'kW, k_c in N/mm²'],
      ['Tool life (Taylor)', 'v T^n = C,  T = (C / v)^(1/n)', 'min, C is the speed for T = 1 min'],
      ['Chvorinov solidification', 't = B M²,  M = V / A', 't in min, M in cm, B in min/cm²'],
      ['Riser check', 'Mr = Vr / Ar ≥ 1.2 M', 'Mr is the riser modulus'],
      ['Welding heat input', 'H = η V I · 60 / (v × 1000)', 'kJ/mm, v in mm/min'],
      ['Bend allowance', 'BA = (π θ / 180)(R + K t)', 'mm, θ in degrees'],
      ['Outside setback', 'OSSB = tan(θ / 2)(R + t)', 'mm'],
      ['Bend deduction', 'BD = 2 OSSB − BA', 'mm'],
      ['Flat length', 'L = L1 + L2 − BD', 'mm, outside flange lengths'],
      ['Process capability', 'Cp = (USL − LSL) / (6σ)', ''],
      ['Process capability, off-centre', 'Cpk = min(USL − μ, μ − LSL) / (3σ)', ''],
      ['Expected defects', 'ppm = 10⁶ [Φ(−(USL − μ)/σ) + Φ((LSL − μ)/σ)]', 'normal process'],
      ['GD&T position deviation', 'Δ = 2 √(dX² + dY²)', 'mm'],
      ['Bonus tolerance', 'hole: actual − MMC;  shaft: MMC − actual', 'mm'],
      ['Allowable position tolerance', 'T + bonus', 'pass when Δ ≤ allowable'],
      ['Virtual condition', 'hole: MMC − T;  shaft: MMC + T', 'mm'],
    ],
  },
]
