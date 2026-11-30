import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import Plot from '../plot.jsx'
import {
  DIGIT_COLOURS,
  MULT_COLOURS,
  TOL_COLOURS,
  decodeResistor,
  encodeResistor,
  ledResistor,
  shockley,
  diodeVoltage,
  halfWaveOutput,
  capacitorRipple,
  biasDivider,
  invertingGain,
  nonInvertingGain,
  unityBuffer,
  summingAmp,
  differentialAmp,
  gbwBandwidth,
  fullPowerBandwidth,
  rcCutoff,
  rcFilter,
  rlcBandpass,
  rlcResponse,
  sallenKeyLP,
  timer555Astable,
  timer555Monostable,
  adcInfo,
  codeToVoltage,
  voltageToCode,
  nyquistCheck,
  dbFromVoltage,
  dbFromPower,
  voltageFromDb,
  powerFromDb,
  cascadeDb,
  convertNumber,
  twosComplement,
  addressSpace,
  GATES,
  truthTable,
} from '../calc/electronics.js'

export default function Electronics() {
  return (
    <>
      <ColourCode />
      <LedResistor />
      <Diode />
      <Rectifier />
      <BiasDivider />
      <OpAmp />
      <SummingDifference />
      <RcFilter />
      <RlcFilter />
      <SallenKey />
      <Timer555 />
      <Converters />
      <Decibels />
      <NumberConversion />
      <TwosComplement />
      <Logic />
    </>
  )
}

// SI units throughout: ohms, volts, amperes, farads, henries, hertz, seconds.

function ColourCode() {
  const form = useForm('elx.colour', { count: '4', b1: 'yellow', b2: 'violet', b3: 'black', mult: 'red', tol: 'gold', ohms: '4700' })
  const five = form.vals.count === '5'
  const bands = five ? [form.vals.b1, form.vals.b2, form.vals.b3, form.vals.mult, form.vals.tol] : [form.vals.b1, form.vals.b2, form.vals.mult, form.vals.tol]
  const d = decodeResistor({ bands })
  const ohms = form.n('ohms')
  const e = ok(ohms) && ohms > 0 ? encodeResistor({ ohms, bandCount: five ? 5 : 4, tol: form.vals.tol }) : null

  const rows = d.valid ? [['Resistance', fmt(d.ohms), 'Ω'], ['Tolerance', `±${d.tolerancePct}`, '%']] : []
  return (
    <Calc title="Resistor colour code" note="Decode bands to ohms, or encode a value to the nearest E12 value. Gold is ×0.1 (multiplier) or ±5 % (tolerance); silver is ×0.01 or ±10 %.">
      <div className="eng-inputs">
        <Choice label="Bands" value={form.vals.count} onChange={(v) => form.set('count', v)} options={[['4', '4-band'], ['5', '5-band']]} />
        <Choice label="Band 1" value={form.vals.b1} onChange={(v) => form.set('b1', v)} options={DIGIT_COLOURS.map((c) => [c, c])} />
        <Choice label="Band 2" value={form.vals.b2} onChange={(v) => form.set('b2', v)} options={DIGIT_COLOURS.map((c) => [c, c])} />
        {five && <Choice label="Band 3" value={form.vals.b3} onChange={(v) => form.set('b3', v)} options={DIGIT_COLOURS.map((c) => [c, c])} />}
        <Choice label="Multiplier" value={form.vals.mult} onChange={(v) => form.set('mult', v)} options={MULT_COLOURS.map((c) => [c, c])} />
        <Choice label="Tolerance" value={form.vals.tol} onChange={(v) => form.set('tol', v)} options={TOL_COLOURS.map((c) => [c, c])} />
      </div>
      <Results rows={rows} message={d.valid ? '' : 'Choose a colour for every band.'} />
      <div className="eng-inputs">
        <Num form={form} name="ohms" label="Encode value (Ω)" />
      </div>
      <Results
        rows={e?.valid ? [['Nearest E12 value', fmt(e.ohms), 'Ω'], ['Bands', e.text, '']] : []}
        message={e?.valid ? '' : 'Enter a positive resistance in ohms that E12 can encode (about 0.01 Ω to 82 MΩ).'}
      />
    </Calc>
  )
}

function LedResistor() {
  const form = useForm('elx.led', { Vs: '5', Vf: '2', I: '0.02' })
  const Vs = form.n('Vs')
  const Vf = form.n('Vf')
  const I = form.n('I')
  const valid = ok(Vs, Vf, I) && Vs > Vf && I > 0
  const r = valid ? ledResistor({ Vs, Vf, I }) : null
  return (
    <Calc title="LED current-limiting resistor" note="R = (Vs − Vf)/I, P = (Vs − Vf) I. Rstd is the next E12 value above R.">
      <div className="eng-inputs">
        <Num form={form} name="Vs" label="Supply Vs (V)" />
        <Num form={form} name="Vf" label="LED forward voltage Vf (V)" />
        <Num form={form} name="I" label="LED current I (A)" />
      </div>
      <Results
        rows={valid ? [['Resistance R', fmt(r.R), 'Ω'], ['Power P', fmt(r.P), 'W'], ['Standard E12 value', fmt(r.Rstd), 'Ω'], ['Current with Rstd', fmt(r.Istd), 'A'], ['Power in Rstd', fmt(r.Pstd), 'W']] : []}
        message={valid ? '' : 'Enter Vs above Vf and a positive current I.'}
      />
    </Calc>
  )
}

function Diode() {
  const form = useForm('elx.diode', { Is: '1e-14', n: '1', T: '300', V: '0.7', I: '0.005' })
  const Is = form.n('Is')
  const n = form.n('n')
  const T = form.n('T')
  const V = form.n('V')
  const I = form.n('I')
  const valid = ok(Is, n, T, V, I) && Is > 0 && n > 0 && T > 0 && I > 0
  const s = valid ? shockley({ Is, n, T, V }) : null
  const dv = valid ? diodeVoltage({ Is, n, T, I }) : null
  return (
    <Calc title="Diode (Shockley equation)" note="I = Is (exp(V/(n VT)) − 1), VT = kT/q (0.02585 V at 300 K). Forward voltage V = n VT ln(I/Is + 1).">
      <div className="eng-inputs">
        <Num form={form} name="Is" label="Saturation current Is (A)" />
        <Num form={form} name="n" label="Ideality factor n" />
        <Num form={form} name="T" label="Temperature T (K)" />
        <Num form={form} name="V" label="Diode voltage V (V)" />
        <Num form={form} name="I" label="Diode current I (A)" />
      </div>
      <Results
        rows={valid ? [['Thermal voltage VT', fmt(s.VT), 'V'], ['Current at V', fmt(s.I), 'A'], ['Voltage at I', fmt(dv.V), 'V']] : []}
        message={valid ? '' : 'Enter positive Is, n, T and I, and a voltage V.'}
      />
    </Calc>
  )
}

function Rectifier() {
  const form = useForm('elx.rect', { Vp: '12', Vd: '0.7', Ic: '0.1', f: '60', C: '0.001' })
  const Vp = form.n('Vp')
  const Vd = form.n('Vd')
  const Ic = form.n('Ic')
  const f = form.n('f')
  const C = form.n('C')
  const valid = ok(Vp, Vd, Ic, f, C) && f > 0 && C > 0
  const o = valid ? halfWaveOutput({ Vp, Vd }) : null
  const rip = valid ? capacitorRipple({ I: Ic, f, C }) : null
  return (
    <Calc title="Half-wave rectifier with capacitor filter" note="Output peak Vp − Vd. Ripple Vr = I/(f C), with f the ripple frequency (60 Hz mains half-wave, 120 Hz full-wave).">
      <div className="eng-inputs">
        <Num form={form} name="Vp" label="Secondary peak Vp (V)" />
        <Num form={form} name="Vd" label="Diode drop Vd (V)" />
        <Num form={form} name="Ic" label="Load current I (A)" />
        <Num form={form} name="f" label="Ripple frequency f (Hz)" />
        <Num form={form} name="C" label="Filter capacitance C (F)" />
      </div>
      <Results
        rows={valid ? [['Output peak Vp − Vd', fmt(o.Vout), 'V'], ['Ripple Vr', fmt(rip.Vr), 'V']] : []}
        message={valid ? '' : 'Enter all values, with positive f and C.'}
      />
    </Calc>
  )
}

function BiasDivider() {
  const form = useForm('elx.bias', { VCC: '12', R1: '47000', R2: '10000', RC: '2200', RE: '1000', beta: '100', VBE: '0.7' })
  const v = Object.fromEntries(['VCC', 'R1', 'R2', 'RC', 'RE', 'beta', 'VBE'].map((k) => [k, form.n(k)]))
  const valid = ok(...Object.values(v)) && v.R1 > 0 && v.R2 > 0 && v.RC >= 0 && v.RE >= 0 && v.beta > 0
  const r = valid ? biasDivider(v) : null
  return (
    <Calc title="BJT voltage-divider bias" note="VTH = VCC R2/(R1+R2), RTH = R1 R2/(R1+R2), IB = (VTH − VBE)/(RTH + (β+1) RE), IC = β IB, VCE = VCC − IC (RC + RE). Active when VCE > 0.2 V.">
      <div className="eng-inputs">
        <Num form={form} name="VCC" label="Supply VCC (V)" />
        <Num form={form} name="R1" label="R1 top (Ω)" />
        <Num form={form} name="R2" label="R2 bottom (Ω)" />
        <Num form={form} name="RC" label="Collector RC (Ω)" />
        <Num form={form} name="RE" label="Emitter RE (Ω)" />
        <Num form={form} name="beta" label="Current gain β" />
        <Num form={form} name="VBE" label="VBE (V)" />
      </div>
      <Results
        rows={valid ? [['Thevenin VTH', fmt(r.VTH), 'V'], ['Thevenin RTH', fmt(r.RTH), 'Ω'], ['Base current IB', fmt(r.IB), 'A'], ['Collector current IC', fmt(r.IC), 'A'], ['VCE', fmt(r.VCE), 'V'], ['Region', r.region, '']] : []}
        message={valid ? '' : 'Enter all values, with R1 and R2 positive, RC and RE zero or more, and β positive.'}
      />
    </Calc>
  )
}

function OpAmp() {
  const form = useForm('elx.opamp', { Rf: '100000', Rin: '10000', Rg: '10000', GBW: '1000000', SR: '500000', Vpeak: '10' })
  const Rf = form.n('Rf')
  const Rin = form.n('Rin')
  const Rg = form.n('Rg')
  const GBW = form.n('GBW')
  const SR = form.n('SR')
  const Vpeak = form.n('Vpeak')
  const valid = ok(Rf, Rin, Rg, GBW, SR, Vpeak) && Rf > 0 && Rin > 0 && Rg > 0 && GBW > 0 && SR > 0 && Vpeak > 0
  const inv = valid ? invertingGain({ Rf, Rin }).gain : NaN
  const non = valid ? nonInvertingGain({ Rf, Rg }).gain : NaN
  const rows = valid
    ? [
        ['Inverting gain −Rf/Rin', fmt(inv), ''],
        ['Non-inverting gain 1 + Rf/Rg', fmt(non), ''],
        ['Unity-gain buffer', fmt(unityBuffer().gain), ''],
        ['Bandwidth, inverting (GBW/|gain|)', fmt(gbwBandwidth({ GBW, gain: inv }).f), 'Hz'],
        ['Bandwidth, non-inverting (GBW/gain)', fmt(gbwBandwidth({ GBW, gain: non }).f), 'Hz'],
        ['Full-power bandwidth fmax', fmt(fullPowerBandwidth({ SR, Vpeak }).fmax), 'Hz'],
      ]
    : []
  return (
    <Calc title="Op-amp gain and bandwidth" note="Gain from resistors. Bandwidth = GBW/|gain|. Full-power bandwidth = SR/(2π Vpeak), with SR in V/s.">
      <div className="eng-inputs">
        <Num form={form} name="Rf" label="Feedback Rf (Ω)" />
        <Num form={form} name="Rin" label="Input Rin (Ω)" />
        <Num form={form} name="Rg" label="Ground leg Rg (Ω)" />
        <Num form={form} name="GBW" label="Gain-bandwidth GBW (Hz)" />
        <Num form={form} name="SR" label="Slew rate SR (V/s)" />
        <Num form={form} name="Vpeak" label="Peak output Vpeak (V)" />
      </div>
      <Results rows={rows} message={valid ? '' : 'Enter positive resistors, GBW, SR and Vpeak.'} />
    </Calc>
  )
}

function SummingDifference() {
  const form = useForm('elx.sum', { V1: '1', V2: '1.5', R1: '10000', R2: '10000', Rf: '100000', Rg: '100000' })
  const V1 = form.n('V1')
  const V2 = form.n('V2')
  const R1 = form.n('R1')
  const R2 = form.n('R2')
  const Rf = form.n('Rf')
  const Rg = form.n('Rg')
  const valid = ok(V1, V2, R1, R2, Rf, Rg) && R1 > 0 && R2 > 0 && Rf > 0 && Rg > 0
  const rows = valid
    ? [
        ['Summing amp Vout = −Rf (V1/R1 + V2/R2)', fmt(summingAmp({ Rf, Vs: [V1, V2], Rs: [R1, R2] }).Vout), 'V'],
        ['Differential amp Vout', fmt(differentialAmp({ R1, Rf, R2, Rg, V1, V2 }).Vout), 'V'],
      ]
    : []
  return (
    <Calc title="Summing and differential amplifiers" note="Summing: Vout = −Rf Σ Vi/Ri. Differential: with R1 = R2 and Rf = Rg, Vout = (Rf/R1)(V2 − V1).">
      <div className="eng-inputs">
        <Num form={form} name="V1" label="Input V1 (V)" />
        <Num form={form} name="V2" label="Input V2 (V)" />
        <Num form={form} name="R1" label="R1 (Ω)" />
        <Num form={form} name="R2" label="R2 (Ω)" />
        <Num form={form} name="Rf" label="Feedback Rf (Ω)" />
        <Num form={form} name="Rg" label="Ground leg Rg (Ω)" />
      </div>
      <Results rows={rows} message={valid ? '' : 'Enter the two voltages and positive resistors.'} />
    </Calc>
  )
}

function RcFilter() {
  const form = useForm('elx.rc', { R: '1000', C: '0.000001', f: '159.15', type: 'low' })
  const R = form.n('R')
  const C = form.n('C')
  const f = form.n('f')
  const valid = ok(R, C, f) && R > 0 && C > 0 && f > 0
  const fc = valid ? rcCutoff({ R, C }).fc : NaN
  const r = valid ? rcFilter({ R, C, f, type: form.vals.type }) : null
  const xs = valid ? Array.from({ length: 201 }, (_, i) => Math.log10(fc) - 3 + (6 * i) / 200) : []
  const ys = valid ? xs.map((x) => rcFilter({ R, C, f: 10 ** x, type: form.vals.type }).db) : []
  return (
    <Calc title="RC filter" note="Cutoff fc = 1/(2π R C). |H| = 1/√(1 + (f/fc)²) for low-pass, (f/fc)/√(1 + (f/fc)²) for high-pass.">
      <div className="eng-inputs">
        <Choice label="Type" value={form.vals.type} onChange={(v) => form.set('type', v)} options={[['low', 'Low-pass'], ['high', 'High-pass']]} />
        <Num form={form} name="R" label="R (Ω)" />
        <Num form={form} name="C" label="C (F)" />
        <Num form={form} name="f" label="Frequency f (Hz)" />
      </div>
      {valid ? (
        <>
          <Results rows={[['Cutoff fc', fmt(r.fc), 'Hz'], ['|H| at f', fmt(r.mag), ''], ['Gain at f', fmt(r.db), 'dB'], ['Phase at f', fmt(r.phaseDeg), '°']]} />
          <Plot xs={xs} ys={ys} xLabel="log10 f (Hz)" yLabel="|H| (dB)" />
        </>
      ) : (
        <Results rows={[]} message="Enter positive R, C and f." />
      )}
    </Calc>
  )
}

function RlcFilter() {
  const form = useForm('elx.rlc', { R: '100', L: '0.01', C: '0.000001', f: '1591.5' })
  const R = form.n('R')
  const L = form.n('L')
  const C = form.n('C')
  const f = form.n('f')
  const valid = ok(R, L, C, f) && R > 0 && L > 0 && C > 0 && f > 0
  const b = valid ? rlcBandpass({ R, L, C }) : null
  const xs = valid ? Array.from({ length: 201 }, (_, i) => Math.log10(b.f0) - 2 + (4 * i) / 200) : []
  const ys = valid ? xs.map((x) => rlcResponse({ R, L, C, f: 10 ** x }).db) : []
  const at = valid ? rlcResponse({ R, L, C, f }) : null
  return (
    <Calc title="Series RLC band-pass" note="Output across R. Centre f0 = 1/(2π√(LC)), bandwidth R/(2πL), Q = f0/BW.">
      <div className="eng-inputs">
        <Num form={form} name="R" label="R (Ω)" />
        <Num form={form} name="L" label="L (H)" />
        <Num form={form} name="C" label="C (F)" />
        <Num form={form} name="f" label="Frequency f (Hz)" />
      </div>
      {valid ? (
        <>
          <Results rows={[['Centre f0', fmt(b.f0), 'Hz'], ['Bandwidth', fmt(b.bandwidth), 'Hz'], ['Q', fmt(b.Q), ''], ['Gain at f', fmt(at.db), 'dB'], ['Phase at f', fmt(at.phaseDeg), '°']]} />
          <Plot xs={xs} ys={ys} xLabel="log10 f (Hz)" yLabel="|H| (dB)" />
        </>
      ) : (
        <Results rows={[]} message="Enter positive R, L, C and f." />
      )}
    </Calc>
  )
}

function SallenKey() {
  const form = useForm('elx.sk', { R1: '10000', R2: '10000', C1: '0.00000001', C2: '0.00000001' })
  const R1 = form.n('R1')
  const R2 = form.n('R2')
  const C1 = form.n('C1')
  const C2 = form.n('C2')
  const valid = ok(R1, R2, C1, C2) && R1 > 0 && R2 > 0 && C1 > 0 && C2 > 0
  const r = valid ? sallenKeyLP({ R1, R2, C1, C2 }) : null
  return (
    <Calc title="Sallen-Key low-pass (unity gain, second order)" note="fc = 1/(2π√(R1R2C1C2)), Q = √(R1R2C1C2)/(C2(R1+R2)), damping ζ = 1/(2Q). Q = 0.707 is Butterworth.">
      <div className="eng-inputs">
        <Num form={form} name="R1" label="R1 (Ω)" />
        <Num form={form} name="R2" label="R2 (Ω)" />
        <Num form={form} name="C1" label="C1 (F)" />
        <Num form={form} name="C2" label="C2 feedback (F)" />
      </div>
      <Results rows={valid ? [['Cutoff fc', fmt(r.fc), 'Hz'], ['Q', fmt(r.Q), ''], ['Damping ζ', fmt(r.zeta), '']] : []} message={valid ? '' : 'Enter positive resistors and capacitors.'} />
    </Calc>
  )
}

function Timer555() {
  const a = useForm('elx.555a', { RA: '1000', RB: '10000', C: '0.00001' })
  const m = useForm('elx.555m', { R: '10000', C: '0.00001' })
  const RA = a.n('RA')
  const RB = a.n('RB')
  const Ca = a.n('C')
  const validA = ok(RA, RB, Ca) && RA > 0 && RB > 0 && Ca > 0
  const r = validA ? timer555Astable({ RA, RB, C: Ca }) : null
  const R = m.n('R')
  const Cm = m.n('C')
  const validM = ok(R, Cm) && R > 0 && Cm > 0
  const t = validM ? timer555Monostable({ R, C: Cm }) : null
  return (
    <>
      <Calc title="555 timer, astable" note="f = 1.44/((RA + 2RB)C), D = (RA + RB)/(RA + 2RB), high time 0.693 (RA + RB) C, low time 0.693 RB C.">
        <div className="eng-inputs">
          <Num form={a} name="RA" label="RA (Ω)" />
          <Num form={a} name="RB" label="RB (Ω)" />
          <Num form={a} name="C" label="C (F)" />
        </div>
        <Results
          rows={validA ? [['Frequency f', fmt(r.f), 'Hz'], ['Duty cycle D', fmt(r.D * 100), '%'], ['High time', fmt(r.tHigh), 's'], ['Low time', fmt(r.tLow), 's']] : []}
          message={validA ? '' : 'Enter positive RA, RB and C.'}
        />
      </Calc>
      <Calc title="555 timer, monostable" note="Pulse width T = 1.1 R C.">
        <div className="eng-inputs">
          <Num form={m} name="R" label="R (Ω)" />
          <Num form={m} name="C" label="C (F)" />
        </div>
        <Results rows={validM ? [['Pulse width T', fmt(t.T), 's']] : []} message={validM ? '' : 'Enter positive R and C.'} />
      </Calc>
    </>
  )
}

function Converters() {
  const form = useForm('elx.conv', { N: '10', Vref: '5', code: '512', V: '2.5', fs: '20000', fmax: '8000' })
  const N = form.n('N')
  const Vref = form.n('Vref')
  const code = form.n('code')
  const V = form.n('V')
  const fs = form.n('fs')
  const fmax = form.n('fmax')
  const validN = ok(N, Vref) && Number.isInteger(N) && N >= 1 && N <= 32 && Vref > 0
  const info = validN ? adcInfo({ N, Vref }) : null
  const codeOk = validN && Number.isInteger(code) && code >= 0 && code < info.levels
  const dac = codeOk ? codeToVoltage({ code, N, Vref }) : null
  const adc = validN && ok(V) ? voltageToCode({ V, N, Vref }) : null
  const nq = ok(fs, fmax) && fs > 0 && fmax > 0 ? nyquistCheck({ fs, fmax }) : null
  const rows = validN
    ? [
        ['Levels 2^N', fmt(info.levels), ''],
        ['LSB Vref/2^N', fmt(info.lsb), 'V'],
        ['Max quantisation error LSB/2', fmt(info.maxQuantError), 'V'],
        ['Ideal SNR 6.02N + 1.76', fmt(info.snr), 'dB'],
        ...(dac ? [['DAC output for code', fmt(dac.V), 'V']] : []),
        ...(adc ? [['ADC code for V (rounded)', String(adc.code) + (adc.clamped ? ' (clamped)' : ''), '']] : []),
        ...(nq ? [['Minimum fs = 2 fmax', fmt(nq.minFs), 'Hz'], ['Nyquist check', nq.ok ? 'OK' : 'Aliasing: fs < 2 fmax', '']] : []),
      ]
    : []
  return (
    <Calc title="ADC and DAC" note="N bits, reference Vref. Code is an integer from 0 to 2^N − 1. The Nyquist check needs fs ≥ 2 fmax.">
      <div className="eng-inputs">
        <Num form={form} name="N" label="Bits N" />
        <Num form={form} name="Vref" label="Reference Vref (V)" />
        <Num form={form} name="code" label="Code (integer)" />
        <Num form={form} name="V" label="Voltage V (V)" />
        <Num form={form} name="fs" label="Sampling fs (Hz)" />
        <Num form={form} name="fmax" label="Highest signal fmax (Hz)" />
      </div>
      <Results rows={rows} message={validN ? '' : 'Enter an integer N from 1 to 32 and a positive Vref.'} />
    </Calc>
  )
}

function Decibels() {
  const form = useForm('elx.db', { vr: '10', pr: '100', db: '20', g1: '20', g2: '6', g3: '-3' })
  const vr = form.n('vr')
  const pr = form.n('pr')
  const db = form.n('db')
  const gs = [form.n('g1'), form.n('g2'), form.n('g3')]
  const rows = [
    ...(ok(vr) && vr > 0 ? [['Voltage ratio → dB', fmt(dbFromVoltage({ ratio: vr }).db), 'dB']] : []),
    ...(ok(pr) && pr > 0 ? [['Power ratio → dB', fmt(dbFromPower({ ratio: pr }).db), 'dB']] : []),
    ...(ok(db) ? [['dB → voltage ratio', fmt(voltageFromDb({ db }).ratio), ''], ['dB → power ratio', fmt(powerFromDb({ db }).ratio), '']] : []),
    ...(ok(...gs) ? [['Cascade total', fmt(cascadeDb({ dbs: gs }).db), 'dB']] : []),
  ]
  return (
    <Calc title="Decibels" note="Voltage: dB = 20 log10(ratio). Power: dB = 10 log10(ratio). Cascaded stages add in dB.">
      <div className="eng-inputs">
        <Num form={form} name="vr" label="Voltage ratio" />
        <Num form={form} name="pr" label="Power ratio" />
        <Num form={form} name="db" label="Gain in dB" />
        <Num form={form} name="g1" label="Stage 1 (dB)" />
        <Num form={form} name="g2" label="Stage 2 (dB)" />
        <Num form={form} name="g3" label="Stage 3 (dB)" />
      </div>
      <Results rows={rows} message={rows.length ? '' : 'Enter a positive ratio or a dB value.'} />
    </Calc>
  )
}

function NumberConversion() {
  const form = useForm('elx.num', { text: '255', base: '10' })
  const r = convertNumber({ text: form.vals.text, base: Number(form.vals.base) })
  return (
    <Calc title="Number conversion" note="Non-negative integer in binary, octal, decimal or hexadecimal.">
      <div className="eng-inputs">
        <Choice label="Base" value={form.vals.base} onChange={(v) => form.set('base', v)} options={[['2', 'Binary'], ['8', 'Octal'], ['10', 'Decimal'], ['16', 'Hexadecimal']]} />
        <label className="eng-field">
          <span className="eng-label">Value</span>
          <input type="text" value={form.vals.text} onChange={(e) => form.set('text', e.target.value)} />
        </label>
      </div>
      <Results
        rows={r.valid ? [['Decimal', r.dec, ''], ['Binary', r.bin, ''], ['Octal', r.oct, ''], ['Hexadecimal', r.hex, '']] : []}
        message={r.valid ? '' : 'Enter digits valid for the chosen base.'}
      />
    </Calc>
  )
}

function TwosComplement() {
  const form = useForm('elx.tc', { N: '8', u: '200' })
  const N = form.n('N')
  const u = form.n('u')
  const valid = Number.isInteger(N) && Number.isInteger(u) && twosComplement({ N, u }).valid
  const t = valid ? twosComplement({ N, u }) : null
  const space = Number.isInteger(N) && N >= 0 ? addressSpace({ N }) : null
  return (
    <Calc title="Two's complement and address space" note="Unsigned N-bit pattern u is read as signed: u − 2^N when u ≥ 2^(N−1). Address space is 2^N.">
      <div className="eng-inputs">
        <Num form={form} name="N" label="Bits N" />
        <Num form={form} name="u" label="Unsigned value u" />
      </div>
      <Results
        rows={[
          ...(valid ? [['Two\u2019s complement value', String(t.signed), ''], ['Bit pattern', t.bits, '']] : []),
          ...(space?.valid ? [['Address space 2^N', fmt(space.count), 'addresses']] : []),
        ]}
        message={valid ? '' : 'Enter N from 1 to 53 and an integer u from 0 to 2^N − 1.'}
      />
    </Calc>
  )
}

function Logic() {
  const form = useForm('elx.logic', { gate: 'XOR' })
  const t = truthTable({ gate: form.vals.gate })
  return (
    <Calc title="Logic gate truth table" note="Two inputs, A and B. 1 is high, 0 is low.">
      <div className="eng-inputs">
        <Choice label="Gate" value={form.vals.gate} onChange={(v) => form.set('gate', v)} options={GATES.map((g) => [g, g])} />
      </div>
      {t.valid && (
        <table className="eng-table">
          <thead>
            <tr>
              <th>A</th>
              <th>B</th>
              <th>{form.vals.gate}</th>
            </tr>
          </thead>
          <tbody>
            {t.rows.map(([a, b, y]) => (
              <tr key={`${a}${b}`}>
                <td>{a}</td>
                <td>{b}</td>
                <td>{y}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </Calc>
  )
}
