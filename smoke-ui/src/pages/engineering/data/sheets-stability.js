// Cheat-sheet rows for stability, Mohr's circle, torsional vibration and Bode. Each row is [quantity, formula, note]. SI units unless a note says otherwise.

export const SHEET_ADDITIONS = [
  {
    id: 'stability',
    title: 'Stability and Frequency Response',
    rows: [
      ['Euler buckling load', 'Pcr = π² E I / (K L)²', 'Use when KL / r > Cc'],
      ['Johnson transition slenderness', 'Cc = √(2 π² E / Sy)', 'Euler above Cc, Johnson at or below'],
      ['Johnson buckling stress', 'σcr = Sy [1 − Sy (KL / r)² / (4 π² E)]', 'Only when KL / r ≤ Cc; Pcr = σcr A'],
      ['Allowable buckling load', 'Pallow = Pcr / n', 'n is the factor of safety'],
      ['Mohr centre and radius', 'C = (σx + σy) / 2,  R = √[((σx − σy) / 2)² + τxy²]', 'Plane stress, tension positive'],
      ['Principal stresses', 'σ1 = C + R,  σ2 = C − R', 'σ1 ≥ σ2'],
      ['Maximum in-plane shear', 'τmax = R', 'Acts at 45 deg to the principal planes'],
      ['Principal angle', 'θp = ½ atan2(2 τxy, σx − σy)', 'Degrees from the x axis to σ1'],
      ['von Mises (plane stress)', "σ′ = √(σ1² − σ1 σ2 + σ2²)", 'Equivalent to √(σx² − σx σy + σy² + 3 τxy²)'],
      ['Shaft torsional stiffness', 'kt = G J / L = π G d⁴ / (32 L)', 'd and L in m, G in Pa, kt in N m/rad'],
      ['Torsion, two discs', 'ωn = √[kt (J1 + J2) / (J1 J2)]', 'J1, J2 in kg m²; fn = ωn / (2π)'],
      ['Torsion, rotor to ground', 'ωn = √(kt / J)', 'One rotor on a shaft, other end grounded'],
      ['First-order system', 'G(s) = K / (τs + 1)', 'Corner frequency 1 / τ'],
      ['First-order magnitude and phase', '|G| = K / √(1 + (ωτ)²),  φ = −atan(ωτ)', 'Magnitude in dB = 20 log10 |G|'],
      ['Second-order system', 'G(s) = ωn² / (s² + 2 ζ ωn s + ωn²)', 'Magnitude 1 / √[(1 − r²)² + (2 ζ r)²], r = ω / ωn'],
      ['Second-order phase', 'φ = −atan2(2 ζ r, 1 − r²)', 'φ = −90 deg at r = 1'],
      ['Resonance peak', 'Mr = 1 / (2 ζ √(1 − ζ²))', 'Only for ζ < 0.707'],
    ],
  },
]
