import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import Plot from '../plot.jsx'
import {
  ohmPower,
  voltageDivider,
  currentDivider,
  thevenin,
  rcTau,
  rcCharge,
  rcDecay,
  timeToFraction,
  rlTau,
  rlRise,
  seriesRLC,
  seriesImpedance,
  resonance,
  pfCorrection,
  threePhase,
  threePhaseRelations,
  transformer,
  transformerEfficiency,
  inductionMotor,
  shaftPower,
  motorEfficiency,
  dcMotor,
  dcNoLoadSpeed,
  dcSpeedAtCurrent,
  wireDrop,
  smallestAwg,
} from '../calc/electrical.js'

export default function Electrical() {
  return (
    <>
      <OhmPower />
      <Dividers />
      <Thevenin />
      <RCTransient />
      <RLTransient />
      <RLC />
      <ACImpedance />
      <PowerFactor />
      <ThreePhase />
      <Transformer />
      <InductionMotor />
      <DCMotor />
      <WireSizing />
    </>
  )
}

// Angles in the calculators are shown in degrees; speeds are entered in rpm and converted to rad/s.
const rpmToRad = (n) => (n * 2 * Math.PI) / 60
const radToRpm = (w) => (w * 60) / (2 * Math.PI)
const ORDER = [
  ['Y', 'Wye (Y): line current equals phase current'],
  ['D', 'Delta (Δ): line voltage equals phase voltage'],
]

function OhmPower() {
  const form = useForm('elec.ohm', { V: '12', I: '', R: '4', P: '' })
  const r = ohmPower({ V: form.n('V'), I: form.n('I'), R: form.n('R'), P: form.n('P') })
  const valid = r !== null && ok(r.V, r.I, r.R, r.P)

  return (
    <Calc title="Ohm's law and power" note="Enter any two of V, I, R, P (leave the others blank). V = I R, P = V I = I² R = V²/R.">
      <div className="eng-inputs">
        <Num form={form} name="V" label="Voltage V (V)" />
        <Num form={form} name="I" label="Current I (A)" />
        <Num form={form} name="R" label="Resistance R (Ω)" />
        <Num form={form} name="P" label="Power P (W)" />
      </div>
      {valid ? (
        <Results
          rows={[
            ['Voltage V', fmt(r.V), 'V'],
            ['Current I', fmt(r.I), 'A'],
            ['Resistance R', fmt(r.R), 'Ω'],
            ['Power P', fmt(r.P), 'W'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter two values that determine the others, with no division by zero (for example R and I, not I = 0 with P given)." />
      )}
    </Calc>
  )
}

function Dividers() {
  const form = useForm('elec.div', { Vin: '12', R1: '1000', R2: '2000', Itot: '0.01' })
  const Vin = form.n('Vin')
  const R1 = form.n('R1')
  const R2 = form.n('R2')
  const Itot = form.n('Itot')
  const valid = ok(Vin, R1, R2, Itot) && R1 > 0 && R2 > 0

  return (
    <Calc title="Voltage and current dividers" note="Voltage divider: R1 and R2 in series across Vin, Vout across R2. Current divider: Itot splits between R1 and R2 in parallel.">
      <div className="eng-inputs">
        <Num form={form} name="Vin" label="Input voltage Vin (V)" />
        <Num form={form} name="R1" label="Resistance R1 (Ω)" />
        <Num form={form} name="R2" label="Resistance R2 (Ω)" />
        <Num form={form} name="Itot" label="Total current Itot (A)" />
      </div>
      {valid ? (
        <Results
          rows={[
            ['Output voltage Vout (series)', fmt(voltageDivider({ Vin, R1, R2 })), 'V'],
            ['Current in R1 (parallel)', fmt(currentDivider({ Itot, R1, R2 }).I1), 'A'],
            ['Current in R2 (parallel)', fmt(currentDivider({ Itot, R1, R2 }).I2), 'A'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter Vin, Itot, and two resistances above zero." />
      )}
    </Calc>
  )
}

function Thevenin() {
  const form = useForm('elec.thev', { V: '12', Rs: '50', RL: '150' })
  const V = form.n('V')
  const Rs = form.n('Rs')
  const RL = form.n('RL')
  const valid = ok(V, Rs, RL) && Rs > 0 && RL >= 0
  const t = valid ? thevenin({ V, Rs, RL }) : null

  return (
    <Calc title="Thevenin and Norton equivalents" note="Source V with series resistance Rs feeding load RL. Vth = V, Rth = Rs, Norton current Isc = Vth / Rth. Maximum power transfer at RL = Rth.">
      <div className="eng-inputs">
        <Num form={form} name="V" label="Source voltage V (V)" />
        <Num form={form} name="Rs" label="Series resistance Rs (Ω)" />
        <Num form={form} name="RL" label="Load resistance RL (Ω)" />
      </div>
      {t ? (
        <Results
          rows={[
            ['Thevenin voltage Vth', fmt(t.Vth), 'V'],
            ['Thevenin resistance Rth', fmt(t.Rth), 'Ω'],
            ['Norton current Isc', fmt(t.Isc), 'A'],
            ['Load current IL', fmt(t.IL), 'A'],
            ['Load voltage VL', fmt(t.VL), 'V'],
            ['Load power PL', fmt(t.PL), 'W'],
            ['Maximum power Pmax (RL = Rth)', fmt(t.Pmax), 'W'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter V, Rs above zero, and RL of zero or more." />
      )}
    </Calc>
  )
}

function RCTransient() {
  const form = useForm('elec.rc', { mode: 'charge', V: '5', R: '1000', C: '0.000001', tmax: '0.005' })
  const { mode } = form.vals
  const V = form.n('V')
  const R = form.n('R')
  const C = form.n('C')
  const tmax = form.n('tmax')
  const valid = ok(V, R, C, tmax) && R > 0 && C > 0 && tmax > 0

  let rows = []
  let xs = []
  let ys = []
  if (valid) {
    const tau = rcTau({ R, C })
    const v = (t) => (mode === 'charge' ? rcCharge({ V, tau, t }) : rcDecay({ V0: V, tau, t }))
    xs = Array.from({ length: 101 }, (_, k) => (k * tmax) / 100)
    ys = xs.map(v)
    rows = [
      ['Time constant τ = RC', fmt(tau), 's'],
      ['Voltage at end time', fmt(v(tmax)), 'V'],
      ['Time for 99 % of the change', fmt(timeToFraction({ tau, f: 0.99 })), 's'],
    ]
  }

  return (
    <Calc title="RC transient" note="Charging from zero: v(t) = V (1 − e^(−t/τ)). Decay from V0: v(t) = V0 e^(−t/τ). τ = RC.">
      <div className="eng-inputs">
        <Choice
          label="Response"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['charge', 'Charging from 0 V'],
            ['decay', 'Decay from V0'],
          ]}
        />
        <Num form={form} name="V" label="Source or initial voltage V (V)" />
        <Num form={form} name="R" label="Resistance R (Ω)" />
        <Num form={form} name="C" label="Capacitance C (F)" />
        <Num form={form} name="tmax" label="End time t (s)" />
      </div>
      {valid ? (
        <>
          <Results rows={rows} />
          <Plot xs={xs} ys={ys} xLabel="t (s)" yLabel="v(t) (V)" />
        </>
      ) : (
        <Results rows={[]} message="Enter V, R and C above zero, and an end time above zero." />
      )}
    </Calc>
  )
}

function RLTransient() {
  const form = useForm('elec.rl', { V: '10', R: '10', L: '0.1', tmax: '0.05' })
  const V = form.n('V')
  const R = form.n('R')
  const L = form.n('L')
  const tmax = form.n('tmax')
  const valid = ok(V, R, L, tmax) && R > 0 && L > 0 && tmax > 0

  let rows = []
  let xs = []
  let ys = []
  if (valid) {
    const tau = rlTau({ L, R })
    const i = (t) => rlRise({ V, R, L, t })
    xs = Array.from({ length: 101 }, (_, k) => (k * tmax) / 100)
    ys = xs.map(i)
    rows = [
      ['Time constant τ = L/R', fmt(tau), 's'],
      ['Final current V/R', fmt(V / R), 'A'],
      ['Current at end time', fmt(i(tmax)), 'A'],
      ['Time for 99 % of final current', fmt(timeToFraction({ tau, f: 0.99 })), 's'],
    ]
  }

  return (
    <Calc title="RL transient" note="Rise from zero: i(t) = (V/R)(1 − e^(−t R/L)). τ = L/R.">
      <div className="eng-inputs">
        <Num form={form} name="V" label="Source voltage V (V)" />
        <Num form={form} name="R" label="Resistance R (Ω)" />
        <Num form={form} name="L" label="Inductance L (H)" />
        <Num form={form} name="tmax" label="End time t (s)" />
      </div>
      {valid ? (
        <>
          <Results rows={rows} />
          <Plot xs={xs} ys={ys} xLabel="t (s)" yLabel="i(t) (A)" />
        </>
      ) : (
        <Results rows={[]} message="Enter V, R and L above zero, and an end time above zero." />
      )}
    </Calc>
  )
}

const DAMPING = { under: 'Underdamped', critical: 'Critically damped', over: 'Overdamped' }

function RLC() {
  const form = useForm('elec.rlc', { R: '10', L: '0.1', C: '0.00001' })
  const R = form.n('R')
  const L = form.n('L')
  const C = form.n('C')
  const valid = ok(R, L, C) && R >= 0 && L > 0 && C > 0
  const r = valid ? seriesRLC({ R, L, C }) : null

  return (
    <Calc title="Series RLC circuit" note="ω0 = 1/√(LC), ζ = (R/2)√(C/L). ζ < 1 underdamped, ζ = 1 critical, ζ > 1 overdamped. ωd = ω0√(1 − ζ²) when underdamped.">
      <div className="eng-inputs">
        <Num form={form} name="R" label="Resistance R (Ω)" />
        <Num form={form} name="L" label="Inductance L (H)" />
        <Num form={form} name="C" label="Capacitance C (F)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Natural frequency ω0', fmt(r.w0), 'rad/s'],
            ['Resonant frequency f0', fmt(r.f0), 'Hz'],
            ['Damping ratio ζ', fmt(r.zeta), ''],
            ['Damping', DAMPING[r.type], ''],
            ['Damped frequency ωd', fmt(r.wd), 'rad/s'],
            ['Quality factor Q', fmt(r.Q), ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter R of zero or more, and L and C above zero." />
      )}
    </Calc>
  )
}

function ACImpedance() {
  const form = useForm('elec.ac', { R: '10', L: '0.01', C: '0.000001', f: '500' })
  const R = form.n('R')
  const L = form.n('L')
  const C = form.n('C')
  const f = form.n('f')
  const valid = ok(R, L, C, f) && R >= 0 && L >= 0 && C > 0 && f > 0
  let rows = []
  if (valid) {
    const w = 2 * Math.PI * f
    const { Z, mag, phase } = seriesImpedance({ R, L, C, w })
    const { f0, Q } = resonance({ L, C, R })
    rows = [
      ['Impedance Z = R + jX', `${fmt(Z.re)} ${Z.im < 0 ? '−' : '+'} j${fmt(Math.abs(Z.im))}`, 'Ω'],
      ['Magnitude |Z|', fmt(mag), 'Ω'],
      ['Phase angle φ', fmt((phase * 180) / Math.PI), '°'],
      ['Resonant frequency f0', fmt(f0), 'Hz'],
      ['Quality factor Q', fmt(Q), ''],
    ]
  }

  return (
    <Calc title="AC impedance and resonance" note="Series R, L and C: Z = R + jωL + 1/(jωC). Phase is positive when inductive. f0 = 1/(2π√(LC)), Q = ω0 L / R.">
      <div className="eng-inputs">
        <Num form={form} name="R" label="Resistance R (Ω)" />
        <Num form={form} name="L" label="Inductance L (H)" />
        <Num form={form} name="C" label="Capacitance C (F)" />
        <Num form={form} name="f" label="Frequency f (Hz)" />
      </div>
      {valid ? <Results rows={rows} /> : <Results rows={[]} message="Enter R and L of zero or more, C and f above zero." />}
    </Calc>
  )
}

function PowerFactor() {
  const form = useForm('elec.pf', { P: '10000', pf1: '0.7', pf2: '0.95', V: '230', f: '60' })
  const P = form.n('P')
  const pf1 = form.n('pf1')
  const pf2 = form.n('pf2')
  const V = form.n('V')
  const f = form.n('f')
  const valid = ok(P, pf1, pf2, V, f) && P >= 0 && pf1 > 0 && pf2 <= 1 && pf2 >= pf1 && V > 0 && f > 0
  const r = valid ? pfCorrection({ P, pf1, pf2, V, f }) : null

  return (
    <Calc title="Power factor correction" note="Single phase, lagging load. Qc = P (tan φ1 − tan φ2) and C = Qc / (V² ω). The target pf2 must be at least pf1.">
      <div className="eng-inputs">
        <Num form={form} name="P" label="Real power P (W)" />
        <Num form={form} name="pf1" label="Existing power factor pf1" />
        <Num form={form} name="pf2" label="Target power factor pf2" />
        <Num form={form} name="V" label="Supply voltage V (V)" />
        <Num form={form} name="f" label="Frequency f (Hz)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Reactive power to supply Qc', fmt(r.Qc), 'var'],
            ['Capacitance C', fmt(r.C), 'F'],
            ['Apparent power before S1', fmt(r.S1), 'VA'],
            ['Apparent power after S2', fmt(r.S2), 'VA'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter P ≥ 0, V and f above zero, and 0 < pf1 ≤ pf2 ≤ 1." />
      )}
    </Calc>
  )
}

function ThreePhase() {
  const form = useForm('elec.three', { Vph: '230', Iph: '10', conn: 'Y', pf: '0.8' })
  const { conn } = form.vals
  const Vph = form.n('Vph')
  const Iph = form.n('Iph')
  const pf = form.n('pf')
  const valid = ok(Vph, Iph, pf) && Vph >= 0 && Iph >= 0 && pf > 0 && pf <= 1
  const rel = valid ? threePhaseRelations({ Vph, Iph, conn }) : null
  const p = rel ? threePhase({ VL: rel.VL, IL: rel.IL, pf }) : null

  return (
    <Calc title="Three-phase balanced load" note="VL = √3 Vph for a wye. Y: IL = Iph. Δ: IL = √3 Iph. P = √3 VL IL pf, S = √3 VL IL.">
      <div className="eng-inputs">
        <Choice label="Connection" value={conn} onChange={(v) => form.set('conn', v)} options={ORDER} />
        <Num form={form} name="Vph" label="Phase voltage Vph (V)" />
        <Num form={form} name="Iph" label="Phase current Iph (A)" />
        <Num form={form} name="pf" label="Power factor pf" />
      </div>
      {p ? (
        <Results
          rows={[
            ['Line voltage VL', fmt(rel.VL), 'V'],
            ['Line current IL', fmt(rel.IL), 'A'],
            ['Apparent power S', fmt(p.S), 'VA'],
            ['Real power P', fmt(p.P), 'W'],
            ['Reactive power Q', fmt(p.Q), 'var'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter Vph and Iph of zero or more, and a power factor above 0 and up to 1." />
      )}
    </Calc>
  )
}

function Transformer() {
  const form = useForm('elec.xfmr', { V1: '2400', I1: '10', N1: '1000', N2: '100', Z: '5', Pout: '10000', Pcore: '100', Pcu: '200' })
  const V1 = form.n('V1')
  const I1 = form.n('I1')
  const N1 = form.n('N1')
  const N2 = form.n('N2')
  const Z = form.n('Z')
  const Pout = form.n('Pout')
  const Pcore = form.n('Pcore')
  const Pcu = form.n('Pcu')
  const valid = ok(V1, I1, N1, N2) && N1 > 0 && N2 > 0
  const t = valid ? transformer({ V1, I1, N1, N2, Z }) : null
  const effValid = ok(Pout, Pcore, Pcu) && Pout >= 0 && Pcore >= 0 && Pcu >= 0 && Pout + Pcore + Pcu > 0

  const rows = []
  if (t) {
    rows.push(['Secondary voltage V2', fmt(t.V2), 'V'], ['Secondary current I2', fmt(t.I2), 'A'])
    if (ok(t.Zref)) rows.push(['Impedance referred to side 1', fmt(t.Zref), 'Ω'])
    if (effValid) rows.push(['Efficiency η', fmt(transformerEfficiency({ Pout, Pcore, Pcu }) * 100), '%'])
  }

  return (
    <Calc title="Transformer (ideal, with turns ratio)" note="V2 = V1 N2/N1, I2 = I1 N1/N2, Z′ = Z (N1/N2)². Efficiency η = Pout / (Pout + Pcore + Pcu). Leave Z blank to skip the referred impedance.">
      <div className="eng-inputs">
        <Num form={form} name="V1" label="Primary voltage V1 (V)" />
        <Num form={form} name="I1" label="Primary current I1 (A)" />
        <Num form={form} name="N1" label="Primary turns N1" />
        <Num form={form} name="N2" label="Secondary turns N2" />
        <Num form={form} name="Z" label="Secondary impedance Z (Ω)" />
        <Num form={form} name="Pout" label="Output power Pout (W)" />
        <Num form={form} name="Pcore" label="Core loss Pcore (W)" />
        <Num form={form} name="Pcu" label="Copper loss Pcu (W)" />
      </div>
      {t ? <Results rows={rows} /> : <Results rows={[]} message="Enter V1 and I1, and turns N1 and N2 above zero." />}
    </Calc>
  )
}

function InductionMotor() {
  const form = useForm('elec.ind', { f: '60', poles: '4', n: '1750', T: '20', Pin: '4000' })
  const f = form.n('f')
  const poles = form.n('poles')
  const n = form.n('n')
  const T = form.n('T')
  const Pin = form.n('Pin')
  const valid = ok(f, poles, n) && f > 0 && Number.isInteger(poles) && poles >= 2 && poles % 2 === 0 && n >= 0
  let rows = []
  if (valid) {
    const { ns, s, fr } = inductionMotor({ f, poles, n })
    rows = [
      ['Synchronous speed ns', fmt(ns), 'rpm'],
      ['Slip s', fmt(s * 100), '%'],
      ['Rotor frequency fr = s f', fmt(fr), 'Hz'],
    ]
    if (ok(T)) {
      const Pout = shaftPower({ T, n })
      rows.push(['Shaft power Pout = T ω', fmt(Pout), 'W'])
      if (Pin > 0) rows.push(['Efficiency Pout / Pin', fmt(motorEfficiency({ Pout, Pin }) * 100), '%'])
    }
  }

  return (
    <Calc title="Induction motor basics" note="ns = 120 f / P, s = (ns − n) / ns, rotor frequency s f. Shaft power P = T ω, efficiency = Pout / Pin. Poles must be an even number.">
      <div className="eng-inputs">
        <Num form={form} name="f" label="Supply frequency f (Hz)" />
        <Num form={form} name="poles" label="Number of poles P" />
        <Num form={form} name="n" label="Rotor speed n (rpm)" />
        <Num form={form} name="T" label="Shaft torque T (N·m)" />
        <Num form={form} name="Pin" label="Input power Pin (W)" />
      </div>
      {valid ? <Results rows={rows} /> : <Results rows={[]} message="Enter f above zero, an even number of poles of 2 or more, and a speed of zero or more." />}
    </Calc>
  )
}

function DCMotor() {
  const form = useForm('elec.dc', { V: '220', Ra: '0.5', Kphi: '2', n: '1000', IL: '20' })
  const V = form.n('V')
  const Ra = form.n('Ra')
  const Kphi = form.n('Kphi')
  const n = form.n('n')
  const IL = form.n('IL')
  const valid = ok(V, Ra, Kphi, n, IL) && Ra > 0 && Kphi > 0 && n >= 0 && IL >= 0
  let rows = []
  if (valid) {
    const m = dcMotor({ V, Ra, Kphi, w: rpmToRad(n) })
    rows = [
      ['Back EMF Eb = Kφ ω', fmt(m.Eb), 'V'],
      ['Armature current Ia', fmt(m.Ia), 'A'],
      ['Torque T = Kφ Ia', fmt(m.T), 'N·m'],
      ['No-load speed', fmt(radToRpm(dcNoLoadSpeed({ V, Kphi }))), 'rpm'],
      ['Speed at load current IL', fmt(radToRpm(dcSpeedAtCurrent({ V, Ra, Kphi, Ia: IL }))), 'rpm'],
    ]
  }

  return (
    <Calc title="DC motor (separately excited)" note="Eb = Kφ ω, Ia = (V − Eb) / Ra, T = Kφ Ia. Kφ is the flux constant in V·s/rad. No-load speed ω = V / Kφ. Speed at current: ω = (V − IL Ra) / Kφ.">
      <div className="eng-inputs">
        <Num form={form} name="V" label="Armature voltage V (V)" />
        <Num form={form} name="Ra" label="Armature resistance Ra (Ω)" />
        <Num form={form} name="Kphi" label="Flux constant Kφ (V·s/rad)" />
        <Num form={form} name="n" label="Operating speed n (rpm)" />
        <Num form={form} name="IL" label="Load current IL (A)" />
      </div>
      {valid ? <Results rows={rows} /> : <Results rows={[]} message="Enter V, Ra and Kφ above zero, and speed and load current of zero or more." />}
    </Calc>
  )
}

function WireSizing() {
  const form = useForm('elec.wire', { L: '30', I: '16', V: '230', mm2: '2.5', maxPct: '3' })
  const L = form.n('L')
  const I = form.n('I')
  const V = form.n('V')
  const mm2 = form.n('mm2')
  const maxPct = form.n('maxPct')
  const valid = ok(L, I, V, mm2, maxPct) && L > 0 && I >= 0 && V > 0 && mm2 > 0 && maxPct >= 0
  const w = valid ? wireDrop({ L, A: mm2 * 1e-6, I, V }) : null
  const size = valid ? smallestAwg({ I, L, V, maxPct }) : null

  return (
    <Calc title="Copper wire sizing (single phase)" note="R = ρ L / A with ρ = 1.68 × 10⁻⁸ Ω·m. Round-trip drop Vdrop = 2 I R. The AWG search uses the table resistance per km for AWG 10 to 20.">
      <div className="eng-inputs">
        <Num form={form} name="L" label="One-way length L (m)" />
        <Num form={form} name="I" label="Current I (A)" />
        <Num form={form} name="V" label="Supply voltage V (V)" />
        <Num form={form} name="mm2" label="Conductor area A (mm²)" />
        <Num form={form} name="maxPct" label="Allowed voltage drop (%)" />
      </div>
      {w ? (
        <>
          <Results
            rows={[
              ['Conductor resistance R', fmt(w.R), 'Ω'],
              ['Voltage drop Vdrop', fmt(w.Vdrop), 'V'],
              ['Percentage drop', fmt(w.pct), '%'],
            ]}
          />
          {size ? (
            <Results rows={[['Smallest AWG within the limit', `AWG ${size.awg} (${size.mm2} mm²)`, '']]} />
          ) : (
            <Results rows={[]} message="No AWG from 10 to 20 meets the limit at this current and length." />
          )}
        </>
      ) : (
        <Results rows={[]} message="Enter L, V and conductor area above zero, a current of zero or more, and an allowed drop of zero or more." />
      )}
    </Calc>
  )
}
