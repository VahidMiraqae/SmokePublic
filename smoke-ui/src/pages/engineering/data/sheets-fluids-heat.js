// Cheat-sheet rows for fluid mechanics and heat transfer additions. Each row is [quantity, formula, note].
export const SHEET_ADDITIONS = [
  {
    id: 'fluids',
    title: 'Fluid mechanics',
    rows: [
      ['Sudden expansion loss', 'K = (1 − A1/A2)²,  hm = K v1² / (2 g)', 'v1 is the upstream velocity'],
      ['Parallel pipes, same head loss', 'Q = Q1 + Q2,  Qi = Ai v,  v = √(2 g h D / (f L))', 'Solve for h by bisection; f from Re'],
      ['Wide channel flow (Manning)', 'Q = (1/n) A R^(2/3) S^(1/2),  A = b y,  R = A / (b + 2 y)', 'S is the bed slope'],
      ['Channel Froude number', 'Fr = V / √(g y)', 'Fr < 1 subcritical, Fr > 1 supercritical'],
      ['Critical depth, wide channel', 'yc = (q² / g)^(1/3),  q = Q / b', ''],
      ['Lift and drag', 'FL = ½ ρ v² CL A,  FD = ½ ρ v² CD A,  L/D = CL / CD', 'A is the reference area'],
      [
        'Flat-plate boundary layer, local',
        'Laminar: δ = 5x / √Rex, Cf = 1.328 / √Rex;  turbulent: δ = 0.37 x / Rex^(1/5), Cf = 0.074 / Rex^(1/5)',
        'Rex = ρ U x / μ; laminar below Rex = 5 × 10⁵',
      ],
      ['Flat-plate drag, one side', 'D′ = ½ ρ U² Cf,avg L', 'Per unit width; Cf,avg from ReL'],
    ],
  },
  {
    id: 'heat',
    title: 'Heat transfer',
    rows: [
      [
        'Natural convection, vertical plate',
        'Ra = g β (Ts − T∞) L³ / (ν α),  Nu = {0.825 + 0.387 Ra^(1/6) / [1 + (0.492/Pr)^(9/16)]^(8/27)}²',
        'Churchill–Chu; β = 1 / T_film;  h = Nu k / L',
      ],
      [
        'Natural convection, horizontal cylinder',
        'Nu = {0.60 + 0.387 Ra^(1/6) / [1 + (0.559/Pr)^(9/16)]^(8/27)}²,  Ra built from D',
        'Churchill–Chu;  h = Nu k / D',
      ],
      [
        'Forced flow over a flat plate, average',
        'Re = ρ U L / μ;  Nu = 0.664 Re^(1/2) Pr^(1/3) (Re < 5 × 10⁵);  Nu = (0.037 Re^(4/5) − 871) Pr^(1/3) (5 × 10⁵ to 10⁷)',
        'h = Nu k / L',
      ],
      [
        'Forced flow over a cylinder (Churchill–Bernstein)',
        'Nu = 0.3 + [0.62 Re^(1/2) Pr^(1/3) / (1 + (0.4/Pr)^(2/3))^(1/4)] [1 + (Re/282000)^(5/8)]^(4/5)',
        'h = Nu k / D',
      ],
      [
        'Film condensation, vertical plate (Nusselt)',
        'h = 0.943 [g ρl (ρl − ρv) h′fg kl³ / (μl L ΔT)]^(1/4),  h′fg = hfg + 0.68 cpl ΔT',
        'Laminar film; ΔT = Tsat − Ts',
      ],
      [
        'Nucleate pool boiling (Rohsenow)',
        'q″ = μl hfg [g (ρl − ρv) / σ]^(1/2) [cpl ΔTe / (Csf hfg Prl^n)]³,  h = q″ / ΔTe',
        'n = 1.0 water, 1.7 other fluids; Csf = 0.013 water on polished copper',
      ],
      [
        'Effectiveness, counterflow',
        'ε = [1 − exp(−NTU (1 − Cr))] / [1 − Cr exp(−NTU (1 − Cr))];  ε = NTU / (1 + NTU) for Cr = 1',
        'Cr = Cmin / Cmax,  NTU = UA / Cmin',
      ],
      ['Effectiveness, parallel flow', 'ε = [1 − exp(−NTU (1 + Cr))] / (1 + Cr)', ''],
      ['Heat rate from effectiveness', 'Q = ε Cmin (Th,in − Tc,in)', ''],
      [
        'Semi-infinite solid, constant surface temperature',
        'T(x,t) = Ts + (Ti − Ts) erf(x / (2 √(α t))),  q″ = k (Ti − Ts) / √(π α t)',
        'q″ is positive when the solid is hotter than the surface',
      ],
      [
        'View factor, coaxial parallel disks',
        'F12 = ½ [S − √(S² − 4 (r2/r1)²)],  S = 1 + (1 + R2²) / R1²,  Ri = ri / L',
        '',
      ],
    ],
  },
]
