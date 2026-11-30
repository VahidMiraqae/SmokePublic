// Vibration, isolation, critical speeds, balancing, torsion, beams, multi-DOF chains and FFT.
// SI units (N, m, kg, s, Pa) unless a name says otherwise. Angles in degrees use names ending in Deg.

import { PI } from './statics.js'
import { G } from './dynamics.js'
import { eigenSymmetric } from './linalg.js'

// --- Forced response, base excitation and isolation ---------------------------

// Steady-state amplitude of m x'' + c x' + k x = F0 cos(w t).
export function forcedResponse({ m, k, c, F0, w }) {
  const wn = Math.sqrt(k / m) // wn = sqrt(k/m)
  const zeta = c / (2 * Math.sqrt(k * m)) // zeta = c / (2 sqrt(k m))
  const r = w / wn // r = w / wn
  const d = Math.sqrt((1 - r * r) ** 2 + (2 * zeta * r) ** 2)
  const X = (F0 / k) / d // X = (F0/k) / sqrt((1-r^2)^2 + (2 zeta r)^2)
  return {
    wn,
    zeta,
    r,
    X,
    magnification: X / (F0 / k),
    phaseDeg: (Math.atan2(2 * zeta * r, 1 - r * r) * 180) / PI, // lag of response behind force
  }
}

// Transmissibility and transmitted force for a force-excited mass.
export function transmissibility({ zeta, r, F0 = 1 }) {
  const num = 1 + (2 * zeta * r) ** 2
  const den = (1 - r * r) ** 2 + (2 * zeta * r) ** 2
  const TR = Math.sqrt(num / den) // TR = sqrt((1+(2 zeta r)^2) / den)
  return { TR, force: TR * F0, isolating: r > Math.SQRT2 ? 'isolating' : 'not isolating' }
}

// Undamped isolator stiffness for a target transmissibility TR < 1: r = sqrt(1+1/TR), k = m w^2 / r^2.
export function stiffnessForTransmissibility({ m, w, TR }) {
  const r = Math.sqrt(1 + 1 / TR) // r = sqrt(1 + 1/TR)
  return { r, k: (m * w * w) / (r * r) } // k = m w^2 / r^2
}

// Base excitation of amplitude Y: relative amplitude Z and absolute amplitude X.
export function baseExcitation({ Y, zeta, r }) {
  const den = Math.sqrt((1 - r * r) ** 2 + (2 * zeta * r) ** 2)
  const Z = (Y * r * r) / den // Z = Y r^2 / sqrt(...)
  const TR = Math.sqrt((1 + (2 * zeta * r) ** 2) / den ** 2) // TR as in transmissibility()
  return { Z, X: Y * TR } // X = Y TR
}

// --- Shaft critical speed ---------------------------------------------------------

// Disk mass m at distance a on a simply supported shaft of length L (E, I in SI).
export function shaftCriticalSimply({ m, a, L, E, I }) {
  const delta = (m * G * a * a * (L - a) * (L - a)) / (3 * E * I * L) // static deflection under the disk
  const wc = Math.sqrt(G / delta) // wc = sqrt(g / delta)
  return { delta, wc, Nc: (60 * wc) / (2 * PI) } // Nc = 60 wc / (2 pi) rpm
}

// Disk mass m at the free end of a cantilever shaft of length L.
export function shaftCriticalCantilever({ m, L, E, I }) {
  const delta = (m * G * L * L * L) / (3 * E * I) // delta = m g L^3 / (3 E I)
  const wc = Math.sqrt(G / delta)
  return { delta, wc, Nc: (60 * wc) / (2 * PI) }
}

// --- Rotor balancing (ISO 1940 / ISO 21940-11 grade G, velocity in mm/s) ------

// Permissible residual unbalance. N in rpm, M rotor mass in kg, G grade in mm/s.
export function permissibleUnbalance({ G: grade, N, M }) {
  const w = (2 * PI * N) / 60 // w = 2 pi N / 60
  const e = grade / w // e = G / w, mm
  const U = M * e * 1000 // U = M e 1000, g mm
  return { w, e, U }
}

// Residual check for a measured unbalance mass m_u at radius r_u, and correction mass at radius r_c.
export function balanceCheck({ Uperm, mu, ru, rc }) {
  const U = mu * ru // U = m_u r_u, g mm
  return { U, pass: U <= Uperm, mc: U / rc } // m_c = U / r_c, g
}

// --- Torsional vibration ----------------------------------------------------------

// Disk I_d at the free end of a shaft fixed at the other end. d, L in m. G in Pa.
export function torsionalOneDisk({ Id, d, L, Gmod }) {
  const J = (PI * d ** 4) / 32 // J = pi d^4 / 32
  const wn = Math.sqrt((Gmod * J) / (Id * L)) // wn = sqrt(G J / (I_d L))
  return { J, wn, fn: wn / (2 * PI) }
}

// Two disks I1, I2 on a shaft of stiffness kt = G J / L.
export function torsionalTwoDisks({ I1, I2, d, L, Gmod }) {
  const J = (PI * d ** 4) / 32
  const kt = (Gmod * J) / L // kt = G J / L
  const wn = Math.sqrt((kt * (I1 + I2)) / (I1 * I2)) // wn = sqrt(kt (I1+I2) / (I1 I2))
  return { J, kt, wn, fn: wn / (2 * PI) }
}

// --- Beam natural frequencies -----------------------------------------------------

const CANTILEVER_BETA_L = [1.8751, 4.6941, 7.8548]

// Euler-Bernoulli beam. EI in N m^2, rhoA in kg/m, L in m. n = 1..3.
export function beamFrequency({ E, I, rho, A, L, n, support }) {
  const base = Math.sqrt((E * I) / (rho * A * L ** 4)) // sqrt(EI / (rho A L^4))
  const lam = support === 'cantilever' ? CANTILEVER_BETA_L[n - 1] : n * PI // beta_n L, or n pi
  const wn = lam * lam * base // wn = (beta L)^2 sqrt(EI / (rho A L^4))
  return { wn, fn: wn / (2 * PI) }
}

// --- Multi-DOF chain (fixed at ground, springs in series, masses in a line) ---------

// Masses m[0..n-1] (kg), springs k[0..n-1] (N/m): k[0] from ground to mass 1, k[i] from mass i to mass i+1.
// Returns natural frequencies and mass-normalised mode shapes (largest |component| = 1).
export function chainModes({ masses, springs }) {
  const n = masses.length
  if (springs.length !== n) throw new Error('Give one spring per mass: the lists must have the same length.')
  if (!masses.every((m) => Number.isFinite(m) && m > 0) || !springs.every((k) => Number.isFinite(k) && k > 0)) {
    throw new Error('Every mass and spring must be a positive number.')
  }
  // Stiffness: K[i][i] = k[i] + k[i+1], K[i][i+1] = -k[i+1]; the last spring has no mass below it.
  const K = Array.from({ length: n }, () => new Array(n).fill(0))
  for (let i = 0; i < n; i++) {
    K[i][i] += springs[i]
    if (i + 1 < n) {
      K[i][i] += springs[i + 1]
      K[i][i + 1] = -springs[i + 1]
      K[i + 1][i] = -springs[i + 1]
    }
  }
  // A = M^(-1/2) K M^(-1/2)
  const s = masses.map((m) => 1 / Math.sqrt(m))
  const A = K.map((row, i) => row.map((v, j) => s[i] * v * s[j]))
  const { values, vectors } = eigenSymmetric(A)
  const modes = vectors.map((v, k) => {
    const x = v.map((vi, i) => s[i] * vi) // x = M^(-1/2) v
    const peak = Math.max(...x.map(Math.abs))
    const shape = x.map((xi) => xi / peak)
    const wn = Math.sqrt(Math.max(values[k], 0)) // w = sqrt(lambda)
    return { lambda: values[k], wn, fn: wn / (2 * PI), shape }
  })
  return { modes }
}

// --- FFT spectrum -----------------------------------------------------------------

// Iterative radix-2 FFT, in place on re and im arrays of equal power-of-two length.
export function fftInPlace(re, im) {
  const n = re.length
  for (let i = 1, j = 0; i < n; i++) {
    let bit = n >> 1
    for (; j & bit; bit >>= 1) j ^= bit
    j ^= bit
    if (i < j) {
      ;[re[i], re[j]] = [re[j], re[i]]
      ;[im[i], im[j]] = [im[j], im[i]]
    }
  }
  for (let len = 2; len <= n; len <<= 1) {
    const ang = (-2 * PI) / len
    const wr = Math.cos(ang)
    const wi = Math.sin(ang)
    for (let i = 0; i < n; i += len) {
      let cr = 1
      let ci = 0
      for (let k = 0; k < len / 2; k++) {
        const a = i + k
        const b = a + len / 2
        const tr = re[b] * cr - im[b] * ci
        const ti = re[b] * ci + im[b] * cr
        re[b] = re[a] - tr
        im[b] = im[a] - ti
        re[a] += tr
        im[a] += ti
        const ncr = cr * wr - ci * wi
        ci = cr * wi + ci * wr
        cr = ncr
      }
    }
  }
}

// Single-sided amplitude spectrum. Samples are zero-padded to a power of two (at most 4096).
// Amplitude = 2 |X_k| / sum(w), where sum(w) is the window sum (N without a window).
export function amplitudeSpectrum({ fs, samples, hann }) {
  const x = samples.filter((v) => Number.isFinite(v))
  if (x.length === 0) throw new Error('Enter at least one sample.')
  if (!(fs > 0)) throw new Error('The sample rate must be positive.')
  if (x.length > 4096) throw new Error('Use at most 4096 samples.')
  if (hann && x.length < 2) throw new Error('A Hann window needs at least two samples.')
  let N = 1
  while (N < x.length) N <<= 1
  const re = new Array(N).fill(0)
  const im = new Array(N).fill(0)
  let sumW = 0
  for (let i = 0; i < N; i++) {
    const w = i < x.length ? (hann ? 0.5 - 0.5 * Math.cos((2 * PI * i) / (x.length > 1 ? x.length - 1 : 1)) : 1) : 0
    if (i < x.length) sumW += w
    re[i] = (i < x.length ? x[i] : 0) * w
  }
  fftInPlace(re, im)
  const half = N / 2
  const freqs = []
  const amps = []
  for (let k = 0; k <= half; k++) {
    freqs.push((k * fs) / N) // f_k = k fs / N
    amps.push((2 * Math.hypot(re[k], im[k])) / sumW) // A_k = 2 |X_k| / sum(w)
  }
  let peak = 0
  for (let k = 1; k <= half; k++) if (amps[k] > amps[peak]) peak = k
  return { N, resolution: fs / N, freqs, amps, peakFreq: freqs[peak], peakAmp: amps[peak] }
}
