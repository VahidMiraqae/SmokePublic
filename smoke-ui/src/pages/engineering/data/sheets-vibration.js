// Cheat-sheet rows for vibration. Each row is [quantity, formula, note]. SI units unless a note says otherwise.

export const SHEET_ADDITIONS = [
  {
    id: 'vibration',
    title: 'Vibration',
    rows: [
      ['Natural angular frequency (one DOF)', 'ωn = √(k / m),  fn = ωn / (2π)', ''],
      ['Damping ratio', 'ζ = c / (2 √(k m))', 'ζ < 1 underdamped, ζ = 1 critical'],
      ['Damped natural frequency', 'ωd = ωn √(1 − ζ²)', 'Only for ζ < 1'],
      ['Logarithmic decrement', 'δ = 2π ζ / √(1 − ζ²)', 'Only for ζ < 1'],
      ['Forced response amplitude', 'X = (F0 / k) / √[(1 − r²)² + (2 ζ r)²]', 'Force F0 cos(ωt), r = ω / ωn'],
      ['Phase lag of response', 'φ = atan2(2 ζ r, 1 − r²)', 'Use atan2 so the lag is right above r = 1'],
      ['Magnification at resonance', 'X / (F0 / k) = 1 / (2 ζ)', 'At r = 1'],
      ['Transmissibility', 'TR = √[(1 + (2 ζ r)²) / ((1 − r²)² + (2 ζ r)²)]', 'Transmitted force = TR F0'],
      ['Isolation condition', 'TR < 1 when r > √2', 'Undamped: TR = 1 / (r² − 1)'],
      ['Undamped isolator stiffness', 'r = √(1 + 1/TR),  k = m ω² / r²', 'Target TR must be below 1'],
      ['Base excitation (base amplitude Y)', 'Z = Y r² / √[(1 − r²)² + (2 ζ r)²],  X = Y TR', 'Z relative to the base, X absolute'],
      ['Shaft disk, simply supported', 'δ = m g a² (L − a)² / (3 E I L)', 'a is the distance from one bearing'],
      ['Shaft disk, cantilever end', 'δ = m g L³ / (3 E I)', 'Disk at the free end'],
      ['Critical speed', 'ωc = √(g / δ),  Nc = 60 ωc / (2π)', 'Nc in rpm'],
      ['Permissible eccentricity (ISO 1940 grade G)', 'e = G / ω,  ω = 2π N / 60', 'G in mm/s, e in mm'],
      ['Permissible unbalance', 'U = M e × 1000', 'U in g·mm, M in kg'],
      ['Residual unbalance check', 'U = m_u r_u ≤ U_perm,  m_c = U / r_c', 'm_c is the correction mass at radius r_c'],
      ['Torsion, disk at free end', 'ωn = √(G J / (I_d L)),  J = π d⁴ / 32', 'Shaft fixed at the other end'],
      ['Torsion, two disks', 'ωn = √[kt (I1 + I2) / (I1 I2)],  kt = G J / L', ''],
      ['Beam, cantilever', 'ωn = (βL)² √(E I / (ρ A L⁴))', 'βL = 1.8751, 4.6941, 7.8548 for modes 1 to 3'],
      ['Beam, simply supported', 'ωn = (n π)² √(E I / (ρ A L⁴))', 'n = 1, 2, 3'],
      ['Multi-DOF modes', 'A = M^(−1/2) K M^(−1/2),  λ = ω²', 'Mode shape x = M^(−1/2) v'],
      ['FFT amplitude', 'A_k = 2 |X_k| / Σw', 'Σw is N without a window; resolution fs / N'],
    ],
  },
]
