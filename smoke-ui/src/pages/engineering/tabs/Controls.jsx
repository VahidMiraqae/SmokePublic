import { Calc, Num, Results, fmt, useForm } from '../common.jsx'
import Plot from '../plot.jsx'
import { PIDDiagram } from '../diagrams.jsx'
import {
  bodeSecondOrder,
  routhHurwitz,
  secondOrderSpecs,
  secondOrderStep,
  zieglerNicholsP,
  zieglerNicholsPI,
  zieglerNicholsPID,
} from '../calc/controls.js'

export default function Controls() {
  return (
    <>
      <Step />
      <Routh />
      <PidTuning />
      <Bode />
    </>
  )
}

// Times in s, natural frequency in rad/s.

function Step() {
  const form = useForm('ctrl.step', { wn: '1', zeta: '0.5' })
  const wn = form.n('wn')
  const zeta = form.n('zeta')
  const valid = wn > 0 && zeta > 0
  const sp = valid ? secondOrderSpecs({ wn, zeta }) : null

  let xs = []
  let ys = []
  if (valid) {
    const tEnd = 8 / (zeta * wn)
    for (let i = 0; i < 300; i++) {
      const t = (tEnd * i) / 299
      xs.push(t)
      ys.push(secondOrderStep({ wn, zeta, t }).y)
    }
  }

  return (
    <Calc
      title="Second-order step response"
      note="Overshoot and peak time are exact for zeta < 1. The 2 % settling time (4 / ζωn) and 10–90 % rise time ((1 + 1.1ζ + 1.4ζ²) / ωn) are approximations."
    >
      <div className="eng-inputs">
        <Num form={form} name="wn" label="Natural frequency ωn (rad/s)" />
        <Num form={form} name="zeta" label="Damping ratio ζ" />
      </div>
      {sp ? (
        <>
          <Results
            rows={
              zeta < 1
                ? [
                    ['Overshoot Mp', fmt(sp.Mp), '%'],
                    ['Peak time tp', fmt(sp.tp), 's'],
                    ['Settling time 2 % (approx.)', fmt(sp.ts), 's'],
                    ['Rise time 10–90 % (approx.)', fmt(sp.tr), 's'],
                  ]
                : [['Overshoot Mp', '0', '%']]
            }
          />
          <Plot xs={xs} ys={ys} xLabel="t (s)" yLabel="y(t)" />
        </>
      ) : (
        <Results rows={[]} message="Enter a positive natural frequency and damping ratio." />
      )}
    </Calc>
  )
}

function Routh() {
  const form = useForm('ctrl.routh', { coeffs: '1, 2, 3, 1' })
  const tokens = form.vals.coeffs
    .split(/[\s,;]+/)
    .filter(Boolean)
    .map(Number)

  let rows = []
  let message = ''
  try {
    const r = routhHurwitz({ coeffs: tokens })
    const status = r.marginal
      ? 'Marginal: a row is zero, so there are roots on the imaginary axis'
      : r.rhp === 0
        ? 'Stable: no roots in the right half-plane'
        : 'Unstable'
    rows = [
      ['Roots in the right half-plane', r.rhp, ''],
      ['Result', status, ''],
    ]
  } catch (e) {
    message = e.message
  }

  return (
    <Calc title="Routh-Hurwitz stability" note="Coefficients from the highest power down, separated by commas. A zero first-column pivot is replaced by 1e-9.">
      <div className="eng-inputs">
        <label className="eng-field eng-wide">
          <span className="eng-label">Polynomial coefficients, highest power first</span>
          <input type="text" value={form.vals.coeffs} onChange={(e) => form.set('coeffs', e.target.value)} />
        </label>
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function PidTuning() {
  const form = useForm('ctrl.pid', { Ku: '10', Tu: '2' })
  const Ku = form.n('Ku')
  const Tu = form.n('Tu')
  const valid = Ku > 0 && Tu > 0
  const table = valid
    ? [
        ['P', zieglerNicholsP({ Ku })],
        ['PI', zieglerNicholsPI({ Ku, Tu })],
        ['PID', zieglerNicholsPID({ Ku, Tu })],
      ]
    : []

  return (
    <Calc title="PID tuning (Ziegler-Nichols closed loop)" note="Ku is the ultimate gain and Tu the ultimate period (s). Ki = Kp / Ti and Kd = Kp Td. A dash means the term is not used.">
      <div className="eng-inputs">
        <Num form={form} name="Ku" label="Ultimate gain Ku" />
        <Num form={form} name="Tu" label="Ultimate period Tu (s)" />
      </div>
      {valid ? (
        <table className="eng-table">
          <thead>
            <tr>
              <th>Controller</th>
              <th>Kp</th>
              <th>Ti (s)</th>
              <th>Td (s)</th>
              <th>Ki</th>
              <th>Kd</th>
            </tr>
          </thead>
          <tbody>
            {table.map(([name, t]) => (
              <tr key={name}>
                <td>{name}</td>
                <td>{fmt(t.Kp)}</td>
                <td>{fmt(t.Ti)}</td>
                <td>{fmt(t.Td)}</td>
                <td>{fmt(t.Ki)}</td>
                <td>{fmt(t.Kd)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : (
        <Results rows={[]} message="Enter a positive ultimate gain and period." />
      )}
      {valid && <PIDDiagram />}
    </Calc>
  )
}

// Frequencies from 0.1 wn to 10 wn, 200 points, spaced evenly in log10 w.
function Bode() {
  const form = useForm('ctrl.bode', { K: '1', wn: '1', zeta: '0.1', w: '1' })
  const K = form.n('K')
  const wn = form.n('wn')
  const zeta = form.n('zeta')
  const w = form.n('w')
  const valid = K > 0 && wn > 0 && zeta >= 0 && w > 0
  const at = valid ? bodeSecondOrder({ K, wn, zeta, w }) : null

  let xs = []
  let mag = []
  let phase = []
  if (valid) {
    for (let i = 0; i < 200; i++) {
      const wi = wn * Math.pow(10, -1 + (2 * i) / 199)
      const p = bodeSecondOrder({ K, wn, zeta, w: wi })
      xs.push(Math.log10(wi))
      mag.push(p.magDb)
      phase.push(p.phaseDeg)
    }
  }

  return (
    <Calc title="Bode plot of K ωn² / (s² + 2ζωn s + ωn²)" note="Magnitude in dB and phase in degrees, from 0.1 ωn to 10 ωn.">
      <div className="eng-inputs">
        <Num form={form} name="K" label="Gain K" />
        <Num form={form} name="wn" label="Natural frequency ωn (rad/s)" />
        <Num form={form} name="zeta" label="Damping ratio ζ" />
        <Num form={form} name="w" label="Frequency ω (rad/s)" />
      </div>
      {at ? (
        <>
          <Results
            rows={[
              ['Magnitude at ω', fmt(at.magDb), 'dB'],
              ['Phase at ω', fmt(at.phaseDeg), 'deg'],
            ]}
          />
          <Plot xs={xs} ys={mag} xLabel="log10 w (rad/s)" yLabel="Magnitude (dB)" />
          <Plot xs={xs} ys={phase} xLabel="log10 w (rad/s)" yLabel="Phase (deg)" />
        </>
      ) : (
        <Results rows={[]} message="Enter a positive gain, natural frequency and frequency, and a damping ratio of zero or more." />
      )}
    </Calc>
  )
}
