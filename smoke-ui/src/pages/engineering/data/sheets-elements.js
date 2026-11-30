// Cheat-sheet rows for machine elements, part A.
export const SHEET_ADDITIONS = [
  {
    id: 'elements',
    title: 'Machine elements',
    rows: [
      ['Bearing equivalent load', 'P = X Fr + Y Fa', 'N; Fr radial, Fa axial'],
      ['Bearing basic life', 'L₁₀ = (C/P)^p', 'million revolutions; p = 3 ball, 10/3 roller'],
      ['Bearing life in hours', 'L₁₀h = 10⁶ (C/P)^p / (60 n)', 'n in rpm'],
      ['Bearing adjusted life', 'L_adj = a₁ L₁₀', 'a₁ = 1 (90 %), 0.62 (95 %), 0.53 (96 %), 0.44 (97 %), 0.33 (98 %), 0.21 (99 %)'],
      ['Basic load for a target life', 'C = P (L_h 60 n / 10⁶)^(1/p)', 'L_h in hours; basic rating'],
      ['Journal bearing pressure', 'P = W / (2 r L)', 'Pa'],
      ['Petroff friction coefficient', 'f = 2π² μ N (r/c) / P', 'N in rev/s, μ in Pa·s'],
      ['Journal friction torque', 'T = f W r', 'N·m'],
      ['Journal power loss', 'H = 2π N T', 'W'],
      ['Sommerfeld number', 'S = (r/c)² μ N / P', 'dimensionless'],
      ['Key shear force', 'F_s = τa w L', 'N'],
      ['Key crushing force', 'F_c = σc (h/2) L', 'N'],
      ['Key torque capacity', 'T = min(F_s, F_c) d/2', 'N·m'],
      ['Open belt length', 'L = 2C + π(D + d)/2 + (D − d)²/(4C)', 'm; D large and d small pulley diameters'],
      ['Open belt wrap, small pulley', 'θ = π − 2 asin((D − d)/(2C))', 'rad'],
      ['Flat belt tension ratio', 'T1/T2 = e^(μθ)', 'μ friction coefficient'],
      ['Belt power', 'P = (T1 − T2) v, v = π d N / 60', 'W; v in m/s, N in rpm'],
      ['Chain pitch-line speed', 'v = z p N / 60000', 'm/s; p in mm, N in rpm'],
      ['Chain tension', 'T = P × 1000 / v', 'N; P in kW'],
    ],
  },
]
