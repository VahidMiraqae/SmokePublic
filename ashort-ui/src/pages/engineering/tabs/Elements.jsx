import { Calc, Choice, Num, Results, fmt, useForm } from '../common.jsx'
import { bearingLife, journalBearing, parallelKey, openBelt, chainDrive } from '../calc/elements.js'

export default function Elements() {
  return (
    <>
      <Bearing />
      <Journal />
      <Key />
      <Belt />
      <Chain />
    </>
  )
}

const RELIABILITY = [
  ['90', '90 % (a1 = 1)'],
  ['95', '95 % (a1 = 0.62)'],
  ['96', '96 % (a1 = 0.53)'],
  ['97', '97 % (a1 = 0.44)'],
  ['98', '98 % (a1 = 0.33)'],
  ['99', '99 % (a1 = 0.21)'],
]

function Bearing() {
  const form = useForm('elm.bearing', {
    C: '20000',
    P: '5000',
    X: '0.56',
    Y: '1.2',
    Fr: '3000',
    Fa: '1000',
    n: '1500',
    type: 'ball',
    rel: '90',
    Lh: '',
  })
  const C = form.n('C')
  const n = form.n('n')
  const Lh = form.n('Lh')
  const r = bearingLife({
    C,
    P: form.n('P'),
    X: form.n('X'),
    Y: form.n('Y'),
    Fr: form.n('Fr'),
    Fa: form.n('Fa'),
    n,
    p: form.vals.type === 'roller' ? 10 / 3 : 3,
    reliability: Number(form.vals.rel),
    targetHours: Lh,
  })

  let rows = []
  let message = ''
  if (!(r.P > 0 && n > 0)) {
    message = 'Enter a positive load (P, or X, Y, Fr, Fa) and a speed above 0 rpm.'
  } else if (!(C > 0) && !(Lh > 0)) {
    message = 'Enter a basic load C, a target life in hours, or both.'
  } else {
    rows = [['Equivalent load P', fmt(r.P), 'N']]
    if (C > 0) {
      rows.push(
        ['Basic life L10', fmt(r.L10), 'million rev'],
        ['Basic life in hours', fmt(r.L10h), 'h'],
        ['Adjusted life', fmt(r.adjusted), 'million rev'],
        ['Adjusted life in hours', fmt(r.adjustedHours), 'h'],
      )
    }
    if (Lh > 0) rows.push(['Required C for target life', fmt(r.requiredC), 'N'])
  }

  return (
    <Calc
      title="Rolling bearing life"
      note="L10 = (C/P)^p million revolutions, p = 3 for ball and 10/3 for roller. Adjusted life = a1 L10. Required C is the basic rating (a1 = 1). Leave P blank to use P = X Fr + Y Fa."
    >
      <div className="eng-inputs">
        <Num form={form} name="C" label="Basic dynamic load C (N)" />
        <Num form={form} name="P" label="Equivalent load P (N), optional" />
        <Num form={form} name="X" label="Radial factor X" />
        <Num form={form} name="Y" label="Axial factor Y" />
        <Num form={form} name="Fr" label="Radial load Fr (N)" />
        <Num form={form} name="Fa" label="Axial load Fa (N)" />
        <Num form={form} name="n" label="Speed n (rpm)" />
        <Choice
          label="Bearing type"
          value={form.vals.type}
          onChange={(v) => form.set('type', v)}
          options={[
            ['ball', 'Ball (p = 3)'],
            ['roller', 'Roller (p = 10/3)'],
          ]}
        />
        <Choice label="Reliability" value={form.vals.rel} onChange={(v) => form.set('rel', v)} options={RELIABILITY} />
        <Num form={form} name="Lh" label="Target life Lh (h), optional" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Journal() {
  const form = useForm('elm.journal', { r: '0.025', c: '0.0003', L: '0.025', W: '2000', N: '25', mu: '0.02' })
  const r = form.n('r')
  const c = form.n('c')
  const L = form.n('L')
  const W = form.n('W')
  const N = form.n('N')
  const mu = form.n('mu')
  const valid = r > 0 && c > 0 && L > 0 && W > 0 && N > 0 && mu > 0
  const j = valid ? journalBearing({ r, c, L, W, N, mu }) : null

  return (
    <Calc
      title="Journal bearing (Petroff and Sommerfeld)"
      note="Full journal bearing. Pressure P = W/(2rL). Petroff friction f = 2π²μN(r/c)/P, torque T = f W r, power loss 2πNT. Sommerfeld number S = (r/c)²μN/P."
    >
      <div className="eng-inputs">
        <Num form={form} name="r" label="Journal radius r (m)" />
        <Num form={form} name="c" label="Radial clearance c (m)" />
        <Num form={form} name="L" label="Bearing length L (m)" />
        <Num form={form} name="W" label="Load W (N)" />
        <Num form={form} name="N" label="Speed N (rev/s)" />
        <Num form={form} name="mu" label="Viscosity μ (Pa·s)" />
      </div>
      {j ? (
        <Results
          rows={[
            ['Bearing pressure P', fmt(j.P), 'Pa'],
            ['Petroff friction coefficient f', fmt(j.f), ''],
            ['Friction torque T', fmt(j.T), 'N·m'],
            ['Power loss', fmt(j.loss), 'W'],
            ['Sommerfeld number S', fmt(j.S), ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive radius, clearance, length, load, speed and viscosity." />
      )}
    </Calc>
  )
}

function Key() {
  const form = useForm('elm.key', { d: '0.03', w: '0.008', h: '0.007', L: '0.03', tauA: '60000000', sigmaC: '120000000' })
  const d = form.n('d')
  const w = form.n('w')
  const h = form.n('h')
  const L = form.n('L')
  const tauA = form.n('tauA')
  const sigmaC = form.n('sigmaC')
  const valid = d > 0 && w > 0 && h > 0 && L > 0 && tauA > 0 && sigmaC > 0
  const k = valid ? parallelKey({ d, w, h, L, tauA, sigmaC }) : null

  return (
    <Calc
      title="Parallel key"
      note="Shear force τa w L and crushing force σc (h/2) L. The torque capacity is set by the weaker of the two: T = min(F) d/2."
    >
      <div className="eng-inputs">
        <Num form={form} name="d" label="Shaft diameter d (m)" />
        <Num form={form} name="w" label="Key width w (m)" />
        <Num form={form} name="h" label="Key height h (m)" />
        <Num form={form} name="L" label="Key length L (m)" />
        <Num form={form} name="tauA" label="Allowable shear τa (Pa)" />
        <Num form={form} name="sigmaC" label="Allowable crushing σc (Pa)" />
      </div>
      {k ? (
        <Results
          rows={[
            ['Shear force', fmt(k.Fs), 'N'],
            ['Crushing force', fmt(k.Fc), 'N'],
            ['Torque capacity', fmt(k.T), 'N·m'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive dimensions and allowable stresses in Pa." />
      )}
    </Calc>
  )
}

function Belt() {
  const form = useForm('elm.belt', { C: '0.5', D: '0.3', d: '0.1', mu: '0.3', N: '1000', T1: '500' })
  const C = form.n('C')
  const D = form.n('D')
  const d = form.n('d')
  const mu = form.n('mu')
  const N = form.n('N')
  const T1 = form.n('T1')
  const valid = C > 0 && d > 0 && D >= d && mu >= 0 && N >= 0 && T1 > 0 && (D - d) / (2 * C) < 1
  const b = valid ? openBelt({ C, D, d, mu, N, T1 }) : null

  return (
    <Calc
      title="Open flat belt drive"
      note="D is the large and d the small pulley diameter. Wrap on the small pulley θ = π − 2 asin((D − d)/(2C)). Power P = (T1 − T2) v with T1/T2 = e^(μθ)."
    >
      <div className="eng-inputs">
        <Num form={form} name="C" label="Centre distance C (m)" />
        <Num form={form} name="D" label="Large pulley diameter D (m)" />
        <Num form={form} name="d" label="Small pulley diameter d (m)" />
        <Num form={form} name="mu" label="Friction coefficient μ" />
        <Num form={form} name="N" label="Small pulley speed N (rpm)" />
        <Num form={form} name="T1" label="Tight-side tension T1 (N)" />
      </div>
      {b ? (
        <Results
          rows={[
            ['Belt length L', fmt(b.L), 'm'],
            ['Wrap angle on small pulley θ', fmt(b.theta), 'rad'],
            ['Tension ratio T1/T2', fmt(b.ratio), ''],
            ['Slack-side tension T2', fmt(b.T2), 'N'],
            ['Belt speed v', fmt(b.v), 'm/s'],
            ['Power transmitted P', fmt(b.P), 'W'],
          ]}
        />
      ) : (
        <Results
          rows={[]}
          message="Enter positive C, d and T1, with D at least d, non-negative μ and N, and (D − d)/(2C) below 1."
        />
      )}
    </Calc>
  )
}

function Chain() {
  const form = useForm('elm.chain', { z: '17', p: '12.7', N: '300', P: '5' })
  const z = form.n('z')
  const pitch = form.n('p')
  const N = form.n('N')
  const power = form.n('P')
  const valid = z > 0 && pitch > 0 && N > 0 && power >= 0
  const c = valid ? chainDrive({ z, p: pitch, N, P: power }) : null

  return (
    <Calc
      title="Roller chain drive"
      note="Pitch-line speed v = z p N / 60000 (m/s), with p in mm and N in rpm. Chain tension T = P × 1000 / v (N), with P in kW."
    >
      <div className="eng-inputs">
        <Num form={form} name="z" label="Teeth z" />
        <Num form={form} name="p" label="Pitch p (mm)" />
        <Num form={form} name="N" label="Speed N (rpm)" />
        <Num form={form} name="P" label="Power P (kW)" />
      </div>
      {c ? (
        <Results
          rows={[
            ['Pitch-line speed v', fmt(c.v), 'm/s'],
            ['Chain tension T', fmt(c.T), 'N'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive teeth, pitch and speed, and a power of zero or more." />
      )}
    </Calc>
  )
}
