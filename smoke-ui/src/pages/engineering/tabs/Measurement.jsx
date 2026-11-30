import { create, all } from 'mathjs'
import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import { bridgeOutput, bridgeStrain, hookeStress, propagate } from '../calc/measurement.js'

const math = create(all)

// Bridge factor f: quarter 1/4, half 1/2, full 1.
const BRIDGES = [
  ['quarter', 'Quarter bridge (1 active gauge, f = 1/4)', 0.25],
  ['half', 'Half bridge (2 active gauges, f = 1/2)', 0.5],
  ['full', 'Full bridge (4 active gauges, f = 1)', 1],
]

export default function Measurement() {
  return (
    <>
      <Bridge />
      <Uncertainty />
    </>
  )
}

function Bridge() {
  const form = useForm('meas.bridge', {
    mode: 'forward',
    bridge: 'quarter',
    Vex: '5',
    GF: '2',
    strain: '1000',
    Vout: '2.5',
    E: '2e11',
  })
  const { mode, bridge } = form.vals
  const Vex = form.n('Vex')
  const GF = form.n('GF')
  const strain = form.n('strain')
  const Vout = form.n('Vout')
  const E = form.n('E')
  const f = BRIDGES.find(([v]) => v === bridge)[2]

  let rows = []
  let message = ''
  let eps = NaN
  if (!(ok(Vex, GF) && Vex > 0 && GF > 0)) {
    message = 'Enter a positive excitation voltage and gauge factor.'
  } else if (mode === 'forward') {
    if (!ok(strain)) message = 'Enter a strain in microstrain.'
    else {
      eps = strain * 1e-6
      const out = bridgeOutput({ Vex, GF, strain: eps, f })
      rows.push(['Output voltage Vout', fmt(out.Vout * 1000), 'mV'])
    }
  } else if (!ok(Vout)) {
    message = 'Enter the measured output in mV.'
  } else {
    eps = bridgeStrain({ Vout: Vout / 1000, Vex, GF, f }).strain
    rows.push(['Strain ε', fmt(eps * 1e6), 'µε'])
  }
  if (ok(eps) && ok(E)) rows.push(['Stress σ = E ε', fmt(hookeStress({ E, strain: eps }).stress / 1e6), 'MPa'])

  return (
    <Calc
      title="Strain gauge bridge"
      note="Vout = Vex · GF · ε · f, with f = 1/4, 1/2 or 1 for quarter, half or full bridge. Strain is in microstrain (µε). Stress σ = E ε, with E in Pa."
    >
      <div className="eng-inputs">
        <Choice
          label="Calculate"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['forward', 'Output voltage from strain'],
            ['inverse', 'Strain from measured output'],
          ]}
        />
        <Choice label="Bridge" value={bridge} onChange={(v) => form.set('bridge', v)} options={BRIDGES.map(([v, t]) => [v, t])} />
        <Num form={form} name="Vex" label="Excitation Vex (V)" />
        <Num form={form} name="GF" label="Gauge factor GF" />
        {mode === 'forward' ? (
          <Num form={form} name="strain" label="Strain ε (µε)" />
        ) : (
          <Num form={form} name="Vout" label="Measured output Vout (mV)" />
        )}
        <Num form={form} name="E" label="Young's modulus E (Pa)" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

// Compile a formula in x, y and z. The sample scope reports unknown names before use.
function parseExpr(expr) {
  if (!expr.trim()) return { error: 'Enter a formula in x, y and z.' }
  try {
    const code = math.parse(expr).compile()
    code.evaluate({ x: 1, y: 1, z: 1 })
    return {
      f: (v) => {
        const out = code.evaluate({ x: v[0], y: v[1], z: v[2] })
        return typeof out === 'number' ? out : NaN
      },
    }
  } catch (e) {
    return { error: e.message.split('\n')[0] }
  }
}

function Uncertainty() {
  const form = useForm('meas.uncert', { expr: 'x * y', x: '2', dx: '0.1', y: '3', dy: '0.2', z: '1', dz: '0' })
  const x = form.n('x')
  const dx = form.n('dx')
  const y = form.n('y')
  const dy = form.n('dy')
  const z = form.n('z')
  const dz = form.n('dz')
  const parsed = parseExpr(form.vals.expr)

  let rows = []
  let message = ''
  if (parsed.error) message = parsed.error
  else if (!ok(x, dx, y, dy, z, dz)) message = 'Enter a number and an absolute uncertainty for x, y and z.'
  else {
    try {
      const r = propagate(parsed.f, [x, y, z], [dx, dy, dz])
      rows = [
        ['f(x, y, z)', fmt(r.value), ''],
        ['Uncertainty δf', fmt(r.delta), ''],
        ['Relative uncertainty δf / |f|', fmt((100 * r.delta) / Math.abs(r.value)), '%'],
      ]
    } catch (e) {
      message = e.message.split('\n')[0]
    }
  }

  return (
    <Calc
      title="Uncertainty propagation (root-sum-square)"
      note="δf = √[Σ (∂f/∂xi · δi)²], with partial derivatives by central difference. Inputs are independent. Use * for multiplication and ^ for powers."
    >
      <div className="eng-inputs">
        <label className="eng-field" style={{ gridColumn: '1 / -1' }}>
          <span className="eng-label">f(x, y, z)</span>
          <input type="text" spellCheck={false} value={form.vals.expr} onChange={(e) => form.set('expr', e.target.value)} />
        </label>
        <Num form={form} name="x" label="Nominal x" />
        <Num form={form} name="dx" label="Absolute uncertainty δx" />
        <Num form={form} name="y" label="Nominal y" />
        <Num form={form} name="dy" label="Absolute uncertainty δy" />
        <Num form={form} name="z" label="Nominal z" />
        <Num form={form} name="dz" label="Absolute uncertainty δz" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}
