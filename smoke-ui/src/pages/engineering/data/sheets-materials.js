// Cheat-sheet rows for materials. Each row is [quantity, formula, note]. SI units unless a note says otherwise.

export const SHEET_ADDITIONS = [
  {
    id: 'materials',
    title: 'Materials',
    rows: [
      ['Basquin fatigue fit (steel)', 'a = (f Sut)² / Se,  b = −(1/3) log10(f Sut / Se),  σa = a N^b', 'Rough approximation; f about 0.9 at 10³ cycles'],
      ['Fatigue life from amplitude', 'N = (σa / a)^(1/b)', 'Valid for roughly 10³ to 10⁶ cycles'],
      ['Endurance limit (steel, estimate)', 'Se ≈ 0.5 Sut', 'Rough estimate only'],
      ['Larson–Miller parameter', 'LMP = T (C + log10 t_r)', 'T in K, t_r in h, C about 20'],
      ['Rupture time from LMP', 't_r = 10^(LMP / T − C)', 'T in K'],
      ['Brinell to tensile strength (steel)', 'Sut ≈ 3.45 HB', 'MPa; approximate, steel only'],
      ['True stress (before necking)', 'σt = σ (1 + e)', 'e is engineering strain'],
      ['True strain (before necking)', 'εt = ln(1 + e)', 'Valid up to the onset of necking'],
    ],
  },
]
