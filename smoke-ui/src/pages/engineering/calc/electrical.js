// Electrical circuits, AC power, transformers, machines and wire sizing. SI units: V, A, ohm, F, H, Hz, W, VA, var.
// Angles in radians unless a name says Deg. Speeds in rad/s unless a name says rpm.

// --- Complex helper (re, im) ------------------------------------------------------------

const cx = (re, im = 0) => ({ re, im })
const cAdd = (a, b) => cx(a.re + b.re, a.im + b.im)
const cMul = (a, b) => cx(a.re * b.re - a.im * b.im, a.re * b.im + a.im * b.re)
const cDiv = (a, b) => {
  const d = b.re * b.re + b.im * b.im
  return cx((a.re * b.re + a.im * b.im) / d, (a.im * b.re - a.re * b.im) / d)
}

// --- Ohm's law and power ----------------------------------------------------------------

// Given any two of V, I, R, P (others NaN or null), return all four. Null when fewer than two are known.
// Uses V = I R, P = V I, P = I² R, P = V²/R; the first pair that determines all four wins.
export function ohmPower({ V, I, R, P }) {
  const known = [V, I, R, P].filter((x) => Number.isFinite(x)).length
  if (known < 2) return null
  let v = V, i = I, r = R, p = P
  for (let k = 0; k < 4; k++) {
    if (!Number.isFinite(v) && Number.isFinite(i) && Number.isFinite(r)) v = i * r
    if (!Number.isFinite(v) && Number.isFinite(p) && Number.isFinite(i) && i !== 0) v = p / i
    if (!Number.isFinite(v) && Number.isFinite(p) && Number.isFinite(r) && r > 0) v = Math.sqrt(p * r)
    if (!Number.isFinite(i) && Number.isFinite(v) && Number.isFinite(r) && r !== 0) i = v / r
    if (!Number.isFinite(i) && Number.isFinite(p) && Number.isFinite(v) && v !== 0) i = p / v
    if (!Number.isFinite(i) && Number.isFinite(p) && Number.isFinite(r) && r > 0) i = Math.sqrt(p / r)
    if (!Number.isFinite(r) && Number.isFinite(v) && Number.isFinite(i) && i !== 0) r = v / i
    if (!Number.isFinite(r) && Number.isFinite(p) && Number.isFinite(i) && i !== 0) r = p / (i * i)
    if (!Number.isFinite(r) && Number.isFinite(p) && Number.isFinite(v) && p !== 0) r = (v * v) / p
    if (!Number.isFinite(p) && Number.isFinite(v) && Number.isFinite(i)) p = v * i
    if (!Number.isFinite(p) && Number.isFinite(i) && Number.isFinite(r)) p = i * i * r
    if (!Number.isFinite(p) && Number.isFinite(v) && Number.isFinite(r) && r !== 0) p = (v * v) / r
  }
  return { V: v, I: i, R: r, P: p }
}

// --- Dividers ------------------------------------------------------------------------------

// Vout = Vin R2 / (R1 + R2), R1 in series with R2 across Vin, Vout across R2.
export function voltageDivider({ Vin, R1, R2 }) {
  return Vin * (R2 / (R1 + R2))
}

// Two resistors in parallel share the total current: I1 = Itot R2/(R1+R2), I2 = Itot R1/(R1+R2).
export function currentDivider({ Itot, R1, R2 }) {
  return { I1: (Itot * R2) / (R1 + R2), I2: (Itot * R1) / (R1 + R2) }
}

// --- Series and parallel combinations -------------------------------------------------------

// Resistance and inductance: series adds, parallel is 1 / sum(1/x). Capacitance is the dual.
export const seriesSum = (xs) => xs.reduce((a, b) => a + b, 0)
export const parallelSum = (xs) => 1 / xs.reduce((a, b) => a + 1 / b, 0)

// --- Thevenin and Norton -------------------------------------------------------------------

// Source V with series Rs feeding load RL. Vth = V, Rth = Rs, Isc = V / Rs. Load current I = Vth / (Rth + RL).
export function thevenin({ V, Rs, RL }) {
  const Vth = V
  const Rth = Rs
  const Isc = V / Rs
  const I = Vth / (Rth + RL)
  return { Vth, Rth, Isc, IL: I, VL: I * RL, PL: I * I * RL, Pmax: (Vth * Vth) / (4 * Rth), RLmax: Rth }
}

// --- RC and RL transients ----------------------------------------------------------------

// Series RC charging from zero: v(t) = V (1 - e^(-t/tau)). Decay from V0: v(t) = V0 e^(-t/tau).
export const rcTau = ({ R, C }) => R * C
export const rcCharge = ({ V, tau, t }) => V * (1 - Math.exp(-t / tau))
export const rcDecay = ({ V0, tau, t }) => V0 * Math.exp(-t / tau)
// Time to reach a fraction f (0 < f < 1) of the final value on charge: t = -tau ln(1 - f).
export const timeToFraction = ({ tau, f }) => -tau * Math.log(1 - f)

// RL rise from zero: i(t) = (V/R)(1 - e^(-t R/L)), tau = L/R.
export const rlTau = ({ L, R }) => L / R
export const rlRise = ({ V, R, L, t }) => (V / R) * (1 - Math.exp((-t * R) / L))

// --- Series RLC ---------------------------------------------------------------------------

// w0 = 1/sqrt(LC); zeta = (R/2) sqrt(C/L); wd = w0 sqrt(1 - zeta²) when underdamped.
// Classification uses zeta: < 1 underdamped, = 1 critically damped, > 1 overdamped.
export function seriesRLC({ R, L, C }) {
  const w0 = 1 / Math.sqrt(L * C)
  const zeta = (R / 2) * Math.sqrt(C / L)
  const type = Math.abs(zeta - 1) < 1e-9 ? 'critical' : zeta < 1 ? 'under' : 'over'
  const wd = zeta < 1 ? w0 * Math.sqrt(1 - zeta * zeta) : NaN
  return { w0, zeta, wd, type, f0: w0 / (2 * Math.PI), Q: (w0 * L) / R }
}

// --- AC impedance and resonance --------------------------------------------------------

// Z = R + j w L + 1/(j w C) as a complex number. Returns magnitude (ohm) and phase (rad).
export function seriesImpedance({ R, L = 0, C = null, w }) {
  const xc = C === null ? 0 : 1 / (w * C)
  const x = w * L - xc
  const Z = cx(R, x)
  return { Z, mag: Math.hypot(R, x), phase: Math.atan2(x, R) }
}

// Series RLC resonance f0 = 1/(2 pi sqrt(LC)) and Q = w0 L / R.
export function resonance({ L, C, R }) {
  const w0 = 1 / Math.sqrt(L * C)
  return { f0: w0 / (2 * Math.PI), Q: (w0 * L) / R }
}

// --- Power factor ------------------------------------------------------------------------

// P = S cos(phi), Q = S sin(phi), S = sqrt(P² + Q²). phi in radians, lagging positive.
export function powerTriangle({ S, pf }) {
  const phi = Math.acos(pf)
  return { P: S * pf, Q: S * Math.sin(phi), S, phi }
}
export function apparentPower({ P, Q }) {
  return { S: Math.hypot(P, Q), pf: P / Math.hypot(P, Q) }
}

// Capacitor for PF correction: Qc = P (tan phi1 - tan phi2), C = Qc / (V² w), w = 2 pi f (single phase).
export function pfCorrection({ P, pf1, pf2, V, f }) {
  const phi1 = Math.acos(pf1)
  const phi2 = Math.acos(pf2)
  const Qc = P * (Math.tan(phi1) - Math.tan(phi2))
  const w = 2 * Math.PI * f
  return { Qc, C: Qc / (V * V * w), S1: P / pf1, S2: P / pf2 }
}

// --- Three-phase ----------------------------------------------------------------------------

// Balanced: VL = sqrt(3) Vph. Y: IL = Iph. Delta: IL = sqrt(3) Iph. Power P = sqrt(3) VL IL pf.
export function threePhase({ VL, IL, pf }) {
  const S = Math.sqrt(3) * VL * IL
  return { S, P: S * pf, Q: S * Math.sqrt(1 - pf * pf) }
}
export function threePhaseRelations({ Vph, Iph, conn }) {
  const VL = conn === 'Y' ? Math.sqrt(3) * Vph : Vph
  const IL = conn === 'Y' ? Iph : Math.sqrt(3) * Iph
  return { VL, IL }
}

// --- Transformer -------------------------------------------------------------------------

// Ideal: V2 = V1 N2/N1, I2 = I1 N1/N2. Impedance referred to side 1: Z' = Z (N1/N2)².
export function transformer({ V1, I1, N1, N2, Z = NaN }) {
  const a = N1 / N2
  return { V2: V1 * (N2 / N1), I2: I1 * a, Zref: Z * a * a }
}
// eta = Pout / (Pout + Pcore + Pcu) with core and copper loss in W.
export const transformerEfficiency = ({ Pout, Pcore, Pcu }) => Pout / (Pout + Pcore + Pcu)

// --- Induction motor ----------------------------------------------------------------------

// ns = 120 f / P (rpm), slip s = (ns - n)/ns, rotor frequency fr = s f.
export function inductionMotor({ f, poles, n }) {
  const ns = (120 * f) / poles
  const s = (ns - n) / ns
  return { ns, s, fr: s * f }
}
// Shaft power P = T w (w = 2 pi n / 60 rad/s), efficiency = Pout / Pin.
export const shaftPower = ({ T, n }) => T * ((2 * Math.PI * n) / 60)
export const motorEfficiency = ({ Pout, Pin }) => Pout / Pin

// --- DC motor -----------------------------------------------------------------------------

// Eb = Ka phi w; Ia = (V - Eb)/Ra; T = Kt Ia (Kt = Ka phi in SI). w in rad/s.
// Given the flux constant Kphi = Ka phi, speed at a load current Ia: w = (V - Ia Ra) / Kphi.
export function dcMotor({ V, Ra, Kphi, w, Ia }) {
  const Eb = Kphi * w
  const IaFromEb = (V - Eb) / Ra
  const T = Kphi * (Ia ?? IaFromEb)
  return { Eb, Ia: IaFromEb, T }
}
export const dcNoLoadSpeed = ({ V, Kphi }) => V / Kphi
export const dcSpeedAtCurrent = ({ V, Ra, Kphi, Ia }) => (V - Ia * Ra) / Kphi

// --- Wire sizing ---------------------------------------------------------------------------

export const RHO_CU = 1.68e-8 // ohm m, copper

// R = rho L / A; single-phase round trip Vdrop = 2 I R; percentage drop = 100 Vdrop / V.
export function wireDrop({ rho = RHO_CU, L, A, I, V }) {
  const R = (rho * L) / A
  const Vdrop = 2 * I * R
  return { R, Vdrop, pct: (100 * Vdrop) / V }
}

// Typical AWG (cross-section mm², resistance ohm/km at 20 °C, copper, solid).
export const AWG = [
  { awg: 10, mm2: 5.26, ohmKm: 3.277 },
  { awg: 12, mm2: 3.31, ohmKm: 5.211 },
  { awg: 14, mm2: 2.08, ohmKm: 8.286 },
  { awg: 16, mm2: 1.31, ohmKm: 13.17 },
  { awg: 18, mm2: 0.823, ohmKm: 20.95 },
  { awg: 20, mm2: 0.518, ohmKm: 33.29 },
]

// Smallest AWG (largest number) whose drop is within maxPct, using the table resistance.
// Returns the AWG entry or null when none of the table sizes qualify.
export function smallestAwg({ I, L, V, maxPct }) {
  const ordered = [...AWG].sort((a, b) => b.awg - a.awg) // smallest wire first
  for (const w of ordered) {
    const R = (w.ohmKm * L) / 1000
    const pct = (100 * 2 * I * R) / V
    if (pct <= maxPct) return { ...w, pct }
  }
  return null
}

// --- Energy cost ---------------------------------------------------------------------------

// kWh = P t / 1000 (P in W, t in h); cost = kWh * tariff.
export function energyCost({ P, hours, tariff }) {
  const kWh = (P * hours) / 1000
  return { kWh, cost: kWh * tariff }
}
