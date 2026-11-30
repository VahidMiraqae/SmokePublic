// Cheat-sheet rows for mechanisms. Each row is [quantity, formula, note]. SI units unless a note says otherwise.

export const SHEET_ADDITIONS = [
  {
    id: 'mechanisms',
    title: 'Mechanisms',
    rows: [
      ['Grashof criterion (four-bar)', 's + l ≤ p + q', 's shortest, l longest, p and q the other two'],
      ['Grashof type', 'Ground shortest: double-crank. Crank or follower shortest: crank-rocker. Coupler shortest: double-rocker', 'Not Grashof: no full rotation of the crank'],
      ['Four-bar loop closure', 'B: |B − A| = b and |B − O4| = c', 'A = a (cos θ2, sin θ2), O4 = (d, 0)'],
      ['Four-bar angles', 'θ3 = angle of (B − A),  θ4 = angle of (B − O4)', 'Two intersections give the open and crossed branches'],
      ['Slider-crank position', 'x = r cos θ + √(l² − r² sin² θ)', 'x from the crank centre, l greater than r'],
      ['Slider-crank velocity', 'v = ω (−r sin θ − r² sin θ cos θ / s),  s = √(l² − r² sin² θ)', 'Constant crank speed ω in rad/s'],
      ['Slider-crank acceleration', 'a = ω² (−r cos θ − r² cos 2θ / s − r⁴ sin² θ cos² θ / s³)', 'Second derivative with respect to θ times ω²'],
      ['Cam rise, simple harmonic', 's = (h/2)(1 − cos(πθ/β)),  v = (hπω / 2β) sin(πθ/β)', 'a = (hπ²ω² / 2β²) cos(πθ/β); θ from 0 to β'],
      ['Cam rise, cycloidal', 's = h(θ/β − sin(2πθ/β) / 2π),  v = (hω/β)(1 − cos(2πθ/β))', 'a = (2πhω² / β²) sin(2πθ/β)'],
      ['Planetary carrier speed (Willis)', 'ωC = (NS ωS + NR ωR) / (NS + NR)', 'Ring NR internal; speeds in rpm'],
      ['Planet teeth', 'NP = (NR − NS) / 2', 'Must be a whole number'],
      ['Two-link arm, forward kinematics', 'x = L1 cos θ1 + L2 cos(θ1 + θ2),  y = L1 sin θ1 + L2 sin(θ1 + θ2)', 'Lengths in m'],
      ['Two-link arm, Jacobian determinant', 'det J = L1 L2 sin θ2', 'Zero at θ2 = 0 or 180 deg (singular)'],
      ['Two-link arm, inverse kinematics', 'c2 = (x² + y² − L1² − L2²) / (2 L1 L2),  θ2 = ±acos c2', 'θ1 = atan2(y, x) − atan2(L2 sin θ2, L1 + L2 cos θ2); unreachable when |c2| > 1'],
    ],
  },
]
