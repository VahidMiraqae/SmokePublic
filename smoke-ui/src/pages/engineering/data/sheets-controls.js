// Cheat-sheet rows for control systems. Each row is [quantity, formula, note].

export const SHEET_ADDITIONS = [
  {
    id: 'controls',
    title: 'Controls',
    rows: [
      ['Second-order system', 'G(s) = ωn² / (s² + 2ζωn s + ωn²)', 'ζ < 1 underdamped, ζ = 1 critical, ζ > 1 overdamped'],
      ['Overshoot', 'Mp = 100 exp(−ζπ / √(1 − ζ²)) %', 'Only for ζ < 1'],
      ['Peak time', 'tp = π / ωd,  ωd = ωn √(1 − ζ²)', 'Only for ζ < 1'],
      ['Settling time, 2 %', 'ts ≈ 4 / (ζ ωn)', 'Approximation for ζ < 1'],
      ['Rise time, 10 to 90 %', 'tr ≈ (1 + 1.1ζ + 1.4ζ²) / ωn', 'Approximation for ζ < 1'],
      ['Step response, ζ < 1', 'y = 1 − e^(−ζωn t) (cos ωd t + ζ / √(1 − ζ²) sin ωd t)', 'Unit step'],
      ['Routh array, cubic s³ + a2 s² + a1 s + a0', 'First column: 1, a2, (a2 a1 − a0) / a2, a0', 'Stable when a2, a0 > 0 and a2 a1 > a0'],
      ['Routh-Hurwitz rule', 'Count sign changes in the first column', 'Equals the number of right-half-plane roots'],
      ['Ziegler-Nichols closed loop, P', 'Kp = 0.5 Ku', 'Ku ultimate gain, Tu ultimate period (s)'],
      ['Ziegler-Nichols closed loop, PI', 'Kp = 0.45 Ku,  Ti = Tu / 1.2', 'Ki = Kp / Ti'],
      ['Ziegler-Nichols closed loop, PID', 'Kp = 0.6 Ku,  Ti = Tu / 2,  Td = Tu / 8', 'Ki = Kp / Ti,  Kd = Kp Td'],
      ['Bode magnitude, second order', '|G| = K / √[(1 − r²)² + (2ζr)²],  r = ω / ωn', 'Magnitude in dB = 20 log10 |G|'],
      ['Bode phase, second order', 'φ = −atan2(2ζr, 1 − r²)', 'φ = −90 deg at r = 1'],
    ],
  },
]
