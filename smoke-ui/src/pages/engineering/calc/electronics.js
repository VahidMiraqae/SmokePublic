// Electronics calculators: resistor colour code, LED and diode circuits, BJT bias, op-amps,
// filters, 555 timer, ADC/DAC, decibels, number conversion and logic. SI units unless a name says otherwise.
// Every function returns a plain object. Functions that can reject inputs return { valid: false }.

const DEG = 180 / Math.PI
const K_OVER_Q = 8.617333262e-5 // Boltzmann constant over electron charge, V/K

// --- Resistor colour code -----------------------------------------------------------

export const DIGIT_COLOURS = ['black', 'brown', 'red', 'orange', 'yellow', 'green', 'blue', 'violet', 'grey', 'white']
// Multiplier colours black..white are 10^0..10^9; gold is ×0.1 and silver ×0.01.
export const MULT_COLOURS = [...DIGIT_COLOURS, 'gold', 'silver']
// Tolerance in percent.
export const TOL = { brown: 1, red: 2, green: 0.5, blue: 0.25, violet: 0.1, grey: 0.05, gold: 5, silver: 10 }
export const TOL_COLOURS = Object.keys(TOL)
const E12 = [1, 1.2, 1.5, 1.8, 2.2, 2.7, 3.3, 3.9, 4.7, 5.6, 6.8, 8.2]

// bands: 4 or 5 colour names. The last band is tolerance, the one before it the multiplier.
// Example: ['yellow','violet','red','gold'] -> 4700 Ω ±5 %.
export function decodeResistor({ bands }) {
  const n = bands?.length
  if (n !== 4 && n !== 5) return { valid: false }
  const digits = bands.slice(0, n - 2).map((c) => DIGIT_COLOURS.indexOf(c))
  const mi = MULT_COLOURS.indexOf(bands[n - 2])
  const tol = bands[n - 1]
  if (digits.some((d) => d < 0) || mi < 0 || !(tol in TOL)) return { valid: false }
  const number = digits.reduce((a, d) => a * 10 + d, 0)
  const ohms = mi <= 9 ? number * 10 ** mi : number / 10 ** (mi === 10 ? 1 : 2)
  return { valid: true, ohms, tolerancePct: TOL[tol] }
}

// Nearest E12 value to x, or the smallest E12 value at or above x when mode is 'up'.
// Returns { m, k, value } with value = m × 10^k.
function e12Near(x, mode = 'nearest') {
  const e = Math.floor(Math.log10(x))
  let best = null
  for (let k = e - 1; k <= e + 1; k++) {
    for (const m of E12) {
      const value = Number(`${m}e${k}`)
      const better =
        mode === 'up'
          ? value >= x * (1 - 1e-9) && (!best || value < best.value)
          : !best || Math.abs(Math.log(value / x)) < Math.abs(Math.log(best.value / x))
      if (better) best = { m, k, value }
    }
  }
  return best
}

// Encodes ohms to the nearest E12 value. bandCount 4 gives two digits, 5 gives three.
// tol is a tolerance colour name. Returns the band colours in order, e.g. ['yellow','violet','red','gold'].
export function encodeResistor({ ohms, bandCount = 4, tol = 'gold' }) {
  if (!(ohms > 0) || (bandCount !== 4 && bandCount !== 5) || !(tol in TOL)) return { valid: false }
  const { m, k, value } = e12Near(ohms)
  const d = bandCount - 2
  const N = Math.round(m * 10 ** (d - 1))
  const exp = k - (d - 1) // value = N × 10^exp
  if (exp < -2 || exp > 9) return { valid: false }
  const multColour = exp >= 0 ? DIGIT_COLOURS[exp] : exp === -1 ? 'gold' : 'silver'
  const bands = [...String(N)].map((c) => DIGIT_COLOURS[+c]).concat(multColour, tol)
  return { valid: true, ohms: value, bands, text: bands.join(' ') }
}

// --- LED current-limiting resistor ----------------------------------------------------

// R = (Vs − Vf)/I, P = (Vs − Vf) I. Rstd is the next E12 value above R, Istd the resulting current.
export function ledResistor({ Vs, Vf, I }) {
  if (!(Vs > Vf && I > 0)) return { valid: false }
  const dV = Vs - Vf
  const R = dV / I
  const Rstd = e12Near(R, 'up').value
  const Istd = dV / Rstd
  return { valid: true, R, P: dV * I, Rstd, Istd, Pstd: dV * Istd }
}

// --- Diode and rectifier --------------------------------------------------------------

// VT = kT/q (about 0.02585 V at 300 K).
export function thermalVoltage({ T = 300 }) {
  return { VT: K_OVER_Q * T }
}

// Shockley: I = Is (exp(V/(n VT)) − 1).
export function shockley({ Is, n = 1, T = 300, V }) {
  const VT = K_OVER_Q * T
  return { VT, I: Is * (Math.exp(V / (n * VT)) - 1) }
}

// Inverse Shockley: V = n VT ln(I/Is + 1).
export function diodeVoltage({ Is, n = 1, T = 300, I }) {
  const VT = K_OVER_Q * T
  return { VT, V: n * VT * Math.log(I / Is + 1) }
}

// Half-wave rectifier peak output with a diode drop Vd (0.7 V default).
export function halfWaveOutput({ Vp, Vd = 0.7 }) {
  return { Vout: Vp - Vd }
}

// Capacitor-filter ripple Vr = I/(f C). f is the ripple frequency (2 × mains for full-wave).
export function capacitorRipple({ I, f, C }) {
  return { Vr: I / (f * C) }
}

// --- BJT voltage-divider bias ---------------------------------------------------------

// VTH = VCC R2/(R1+R2), RTH = R1 R2/(R1+R2), IB = (VTH − VBE)/(RTH + (β+1) RE), IC = β IB,
// VCE = VCC − IC (RC + RE). Active when VCE > 0.2 V. With IB ≤ 0 the device is cut off and IC = 0.
export function biasDivider({ VCC, R1, R2, RC, RE, beta, VBE = 0.7 }) {
  const VTH = (VCC * R2) / (R1 + R2)
  const RTH = (R1 * R2) / (R1 + R2)
  const IB = (VTH - VBE) / (RTH + (beta + 1) * RE)
  const IC = IB > 0 ? beta * IB : 0
  const VCE = VCC - IC * (RC + RE)
  const region = IB <= 0 ? 'cutoff' : VCE > 0.2 ? 'active' : 'saturation'
  return { VTH, RTH, IB, IC, VCE, region }
}

// --- Op-amps --------------------------------------------------------------------------

export const invertingGain = ({ Rf, Rin }) => ({ gain: -Rf / Rin })
export const nonInvertingGain = ({ Rf, Rg }) => ({ gain: 1 + Rf / Rg })
export const unityBuffer = () => ({ gain: 1 })

// Vout = −Rf Σ (Vi/Ri).
export function summingAmp({ Rf, Vs, Rs }) {
  return { Vout: -Rf * Vs.reduce((a, v, i) => a + v / Rs[i], 0) }
}

// Inverting input: V1 through R1, feedback Rf. Non-inverting input: V2 through R2, to ground through Rg.
// Vout = V+ (1 + Rf/R1) − V1 Rf/R1 with V+ = V2 Rg/(R2 + Rg).
export function differentialAmp({ R1, Rf, R2, Rg, V1, V2 }) {
  const Vp = (V2 * Rg) / (R2 + Rg)
  return { Vout: Vp * (1 + Rf / R1) - (V1 * Rf) / R1 }
}

// Closed-loop bandwidth f = GBW / |gain|.
export function gbwBandwidth({ GBW, gain }) {
  return { f: GBW / Math.abs(gain) }
}

// Full-power bandwidth fmax = SR / (2π Vpeak), SR in V/s.
export function fullPowerBandwidth({ SR, Vpeak }) {
  return { fmax: SR / (2 * Math.PI * Vpeak) }
}

// --- Passive filters ------------------------------------------------------------------

export function rcCutoff({ R, C }) {
  return { fc: 1 / (2 * Math.PI * R * C) }
}

// RC filter response at frequency f (Hz). type is 'low' or 'high'. phaseDeg in degrees.
export function rcFilter({ R, C, f, type = 'low' }) {
  const fc = 1 / (2 * Math.PI * R * C)
  const x = f / fc
  const mag = type === 'high' ? x / Math.sqrt(1 + x * x) : 1 / Math.sqrt(1 + x * x)
  const phaseDeg = type === 'high' ? Math.atan2(1, x) * DEG : -Math.atan(x) * DEG
  return { fc, mag, db: 20 * Math.log10(mag), phaseDeg }
}

// Series RLC band-pass (output across R): centre f0 = 1/(2π√(LC)), bandwidth R/(2πL), Q = f0/BW.
export function rlcBandpass({ R, L, C }) {
  const f0 = 1 / (2 * Math.PI * Math.sqrt(L * C))
  const bandwidth = R / (2 * Math.PI * L)
  return { f0, bandwidth, Q: f0 / bandwidth }
}

// Series RLC response across R at frequency f (Hz).
export function rlcResponse({ R, L, C, f }) {
  const w = 2 * Math.PI * f
  const X = w * L - 1 / (w * C)
  const mag = R / Math.sqrt(R * R + X * X)
  return { mag, db: 20 * Math.log10(mag), phaseDeg: -Math.atan2(X, R) * DEG }
}

// Unity-gain Sallen-Key low-pass: fc = 1/(2π√(R1R2C1C2)), Q = √(R1R2C1C2)/(C2(R1+R2)), ζ = 1/(2Q).
export function sallenKeyLP({ R1, R2, C1, C2 }) {
  const root = Math.sqrt(R1 * R2 * C1 * C2)
  const Q = root / (C2 * (R1 + R2))
  return { fc: 1 / (2 * Math.PI * root), Q, zeta: 1 / (2 * Q) }
}

// --- 555 timer ------------------------------------------------------------------------

// Astable: f = 1.44/((RA + 2RB)C), D = (RA + RB)/(RA + 2RB), tHigh = 0.693 (RA + RB) C, tLow = 0.693 RB C.
export function timer555Astable({ RA, RB, C }) {
  return {
    f: 1.44 / ((RA + 2 * RB) * C),
    D: (RA + RB) / (RA + 2 * RB),
    tHigh: 0.693 * (RA + RB) * C,
    tLow: 0.693 * RB * C,
  }
}

// Monostable pulse width T = 1.1 R C.
export function timer555Monostable({ R, C }) {
  return { T: 1.1 * R * C }
}

// --- ADC and DAC ----------------------------------------------------------------------

// LSB = Vref/2^N, levels = 2^N, max quantisation error = LSB/2, ideal SNR = 6.02 N + 1.76 dB.
export function adcInfo({ N, Vref }) {
  const levels = 2 ** N
  const lsb = Vref / levels
  return { levels, lsb, maxQuantError: lsb / 2, snr: 6.02 * N + 1.76 }
}

// Output voltage for a code (DAC output, or the voltage an ADC code represents): V = Vref code / 2^N.
export function codeToVoltage({ code, N, Vref }) {
  return { V: (Vref * code) / 2 ** N }
}

// Code for a voltage, rounded to nearest and clamped to 0..2^N − 1.
export function voltageToCode({ V, N, Vref }) {
  const max = 2 ** N - 1
  const raw = Math.round(V / (Vref / 2 ** N))
  const code = Math.min(max, Math.max(0, raw))
  return { code, clamped: code !== raw }
}

// Nyquist check: fs ≥ 2 fmax.
export function nyquistCheck({ fs, fmax }) {
  return { ok: fs >= 2 * fmax, minFs: 2 * fmax }
}

// --- Decibels -------------------------------------------------------------------------

export const dbFromVoltage = ({ ratio }) => ({ db: 20 * Math.log10(ratio) })
export const dbFromPower = ({ ratio }) => ({ db: 10 * Math.log10(ratio) })
export const voltageFromDb = ({ db }) => ({ ratio: 10 ** (db / 20) })
export const powerFromDb = ({ db }) => ({ ratio: 10 ** (db / 10) })
// Cascaded gains add in dB.
export const cascadeDb = ({ dbs }) => ({ db: dbs.reduce((a, b) => a + b, 0) })

// --- Number conversion and logic ------------------------------------------------------

const BASE_RE = { 2: /^[01]+$/, 8: /^[0-7]+$/, 10: /^\d+$/, 16: /^[0-9a-f]+$/i }

// text is a non-negative integer written in base 2, 8, 10 or 16. Returns every base as a string.
export function convertNumber({ text, base }) {
  const s = String(text ?? '').trim()
  if (!BASE_RE[base] || !BASE_RE[base].test(s)) return { valid: false }
  const n = parseInt(s, base)
  if (!Number.isSafeInteger(n)) return { valid: false }
  return { valid: true, dec: String(n), bin: n.toString(2), oct: n.toString(8), hex: n.toString(16).toUpperCase() }
}

// Two's complement value of the unsigned N-bit pattern u.
export function twosComplement({ N, u }) {
  if (!Number.isInteger(N) || N < 1 || N > 53 || !Number.isInteger(u) || u < 0 || u >= 2 ** N) return { valid: false }
  const signed = u >= 2 ** (N - 1) ? u - 2 ** N : u
  return { valid: true, signed, bits: u.toString(2).padStart(N, '0') }
}

// Number of distinct addresses for an N-bit address bus: 2^N.
export function addressSpace({ N }) {
  if (!Number.isInteger(N) || N < 0 || N > 53) return { valid: false }
  return { valid: true, count: 2 ** N }
}

export const GATES = ['AND', 'OR', 'NAND', 'NOR', 'XOR', 'XNOR']
const GATE_FN = {
  AND: (a, b) => a & b,
  OR: (a, b) => a | b,
  NAND: (a, b) => 1 - (a & b),
  NOR: (a, b) => 1 - (a | b),
  XOR: (a, b) => a ^ b,
  XNOR: (a, b) => 1 - (a ^ b),
}

// Rows are [a, b, output] for the four input combinations.
export function truthTable({ gate }) {
  const f = GATE_FN[gate]
  if (!f) return { valid: false }
  return { valid: true, rows: [[0, 0], [0, 1], [1, 0], [1, 1]].map(([a, b]) => [a, b, f(a, b)]) }
}
