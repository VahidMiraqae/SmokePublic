export const SHEET_ADDITIONS = [
  {
    id: 'elements',
    title: 'Machine elements',
    rows: [
      ['Disk clutch torque, uniform pressure', 'T = n μ F (2/3)(ro³ − ri³)/(ro² − ri²)', 'n faces, μ friction, F axial force (N)'],
      ['Disk clutch torque, uniform wear', 'T = n μ F (ro + ri)/2', 'Mean effective radius (ro + ri)/2'],
      ['Fillet weld throat', 't = 0.707 h', 'h leg size (m)'],
      ['Fillet weld capacity', 'F = n · 0.707 h l τ', 'l weld length (m), τ allowable shear (Pa)'],
      ['Riveted joint shear', 'F = n π d²/4 · τa', 'Joint capacity is the smallest of shear, bearing and tearing'],
      ['Riveted joint bearing', 'F = n d t σb', 'Plate bearing on the rivet'],
      ['Riveted joint tearing', 'F = (w − n d) t σt', 'Net section of the plate'],
      ['Bolt load under external load', 'Pb = C P + Fi', 'C = kb/(kb + km)'],
      ['Clamping force on members', 'Fm = Fi − (1 − C) P', 'Joint separates when P ≥ Fi/(1 − C)'],
      ['Gear tooth bending stress (Lewis)', 'σ = Wt/(F m Y), Y = 0.484 − 2.87/N', 'Approximate 20° full-depth form factor; F and m in mm, σ in MPa'],
      ['Torsion spring Wahl factor', 'Ki = (4C² − C − 1)/(4C(C − 1)), C = D/d', 'Bending stress σ = Ki 32 M/(π d³)'],
      ['Torsion spring rate', 'kθ = E d⁴/(64 D N)', 'N·m/rad; deflection angle = M/kθ'],
      ['Leaf spring bending stress', 'σ = 6 F L/(b h²)', 'Constant-thickness cantilever with end load'],
      ['Leaf spring tip deflection', 'δ = 4 F L³/(E b h³), k = F/δ', 'Rate k in N/m'],
    ],
  },
]
