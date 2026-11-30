// Materials: fatigue life, creep, hardness and true stress. SI units (Pa, K, h) unless a name says otherwise.

// Basquin fit to the S-N line (Shigley steel approximation).
// a = (f Sut)^2 / Se;  b = -(1/3) log10(f Sut / Se);  N = (sigma_a / a)^(1/b)
export function basquinConstants({ Sut, Se, f }) {
  const a = ((f * Sut) ** 2) / Se
  const b = (-1 / 3) * Math.log10((f * Sut) / Se)
  return { a, b }
}

// Cycles to failure for stress amplitude sigmaA.
export function fatigueLife({ Sut, Se, f, sigmaA }) {
  const { a, b } = basquinConstants({ Sut, Se, f })
  return { a, b, N: (sigmaA / a) ** (1 / b) }
}

// Stress amplitude for a given life N: sigma_a = a N^b.
export function fatigueStress({ Sut, Se, f, N }) {
  const { a, b } = basquinConstants({ Sut, Se, f })
  return a * N ** b
}

// Larson-Miller parameter: LMP = T (C + log10 t_r), T in K, t_r in h.
export function larsonMillerParameter({ T, tr, C }) {
  return T * (C + Math.log10(tr))
}

// Rupture time from LMP: t_r = 10^(LMP / T - C), in h.
export function larsonMillerTime({ T, LMP, C }) {
  return 10 ** (LMP / T - C)
}

// Brinell hardness to tensile strength, steel approximation: Sut = 3.45 HB (MPa).
export function brinellToUts({ HB }) {
  return 3.45 * HB
}

// Inverse: HB = Sut / 3.45 (Sut in MPa).
export function utsToBrinell({ Sut }) {
  return Sut / 3.45
}

// True stress and strain before necking: sigma_t = sigma (1 + e), eps_t = ln(1 + e).
export function trueStressStrain({ sigma, e }) {
  return { sigmaT: sigma * (1 + e), epsT: Math.log(1 + e) }
}
