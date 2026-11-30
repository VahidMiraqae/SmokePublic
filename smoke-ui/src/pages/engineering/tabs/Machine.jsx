import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import { GearPairDiagram } from '../diagrams.jsx'
import {
  boltStressArea,
  boltPreloadFromTorque,
  boltTorqueForPreload,
  helicalSpring,
  gearTrain,
  fatigueGoodman,
  clearanceFit,
  toleranceStack,
} from '../calc/machine.js'
import { shaftDiameter, shaftMaxShear } from '../calc/statics.js'

export default function Machine() {
  return (
    <>
      <Bolt />
      <Spring />
      <Shaft />
      <Gears />
      <Fatigue />
      <Fit />
      <Tolerances />
    </>
  )
}

// Machine elements use mm, N, N·m and MPa, which is how drawings and catalogues list them.

function Bolt() {
  const form = useForm('machine.bolt', { mode: 'preload', d: '10', p: '1.5', T: '50', F: '23000', K: '0.2' })
  const { mode } = form.vals
  const d = form.n('d')
  const p = form.n('p')
  const T = form.n('T')
  const F = form.n('F')
  const K = form.n('K')
  const geometryOk = d > 0 && p > 0 && K > 0

  let rows = []
  let message = ''
  if (!geometryOk) {
    message = 'Enter a positive diameter, pitch and nut factor K.'
  } else {
    const At = boltStressArea({ d: d / 1000, p: p / 1000 }) * 1e6 // mm^2
    if (mode === 'preload') {
      if (!(T > 0)) message = 'Enter a positive tightening torque.'
      else {
        const { preload } = boltPreloadFromTorque({ T, d: d / 1000, K })
        rows = [
          ['Preload Fi', fmt(preload), 'N'],
          ['Tensile stress area At', fmt(At), 'mm²'],
          ['Preload stress', fmt(preload / At), 'MPa'],
        ]
      }
    } else if (!(F > 0)) {
      message = 'Enter a positive preload.'
    } else {
      const { torque } = boltTorqueForPreload({ F, d: d / 1000, K })
      rows = [
        ['Tightening torque', fmt(torque), 'N·m'],
        ['Tensile stress area At', fmt(At), 'mm²'],
        ['Preload stress', fmt(F / At), 'MPa'],
      ]
    }
  }

  return (
    <Calc
      title="Bolt preload and torque"
      note="Torque T = K F d. K is about 0.20 for dry threads and 0.15 for lubricated ones. Pitch p is 1.5 for M10 coarse, 1.75 for M12, 2.5 for M20."
    >
      <div className="eng-inputs">
        <Choice
          label="Calculate"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['preload', 'Preload from torque'],
            ['torque', 'Torque for a preload'],
          ]}
        />
        <Num form={form} name="d" label="Nominal diameter d (mm)" />
        <Num form={form} name="p" label="Thread pitch p (mm)" />
        <Num form={form} name="K" label="Nut factor K" />
        {mode === 'preload' ? (
          <Num form={form} name="T" label="Tightening torque T (N·m)" />
        ) : (
          <Num form={form} name="F" label="Target preload Fi (N)" />
        )}
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Spring() {
  const form = useForm('machine.spring', { d: '2', D: '16', Na: '10', G: '79.3', F: '10' })
  const d = form.n('d')
  const D = form.n('D')
  const Na = form.n('Na')
  const G = form.n('G')
  const F = form.n('F')
  const valid = d > 0 && D > d && Na > 0 && G > 0 && ok(F)
  const s = valid ? helicalSpring({ G: G * 1e9, d: d / 1000, D: D / 1000, Na, F }) : null

  return (
    <Calc
      title="Helical compression spring"
      note="Wire diameter d and mean coil diameter D in mm. G is the shear modulus in GPa (steel about 79.3). The spring index C = D/d should be between 4 and 12."
    >
      <div className="eng-inputs">
        <Num form={form} name="d" label="Wire diameter d (mm)" />
        <Num form={form} name="D" label="Mean coil diameter D (mm)" />
        <Num form={form} name="Na" label="Active coils Na" />
        <Num form={form} name="G" label="Shear modulus G (GPa)" />
        <Num form={form} name="F" label="Load F (N)" />
      </div>
      {s ? (
        <Results
          rows={[
            ['Spring rate k', fmt(s.k / 1000), 'N/mm'],
            ['Deflection under F', fmt(s.deflection * 1000), 'mm'],
            ['Shear stress with Wahl factor', fmt(s.tau / 1e6), 'MPa'],
            ['Spring index C', fmt(s.C), ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive values, with D larger than d." />
      )}
    </Calc>
  )
}

function Shaft() {
  const form = useForm('machine.shaft', { mode: 'diameter', M: '100', T: '50', tau: '50', d: '30' })
  const { mode } = form.vals
  const M = form.n('M')
  const T = form.n('T')
  const tau = form.n('tau')
  const d = form.n('d')

  let rows = []
  let message = ''
  if (!ok(M, T) || M < 0 || T < 0) {
    message = 'Enter a bending moment and torque of zero or more.'
  } else if (mode === 'diameter') {
    if (!(tau > 0)) message = 'Enter a positive allowable shear stress.'
    else {
      const dm = shaftDiameter({ M, T, tauAllow: tau * 1e6 })
      rows = [['Minimum diameter', fmt(dm * 1000), 'mm']]
    }
  } else if (!(d > 0)) {
    message = 'Enter a positive diameter.'
  } else {
    const tm = shaftMaxShear({ M, T, d: d / 1000 }) / 1e6
    rows = [['Maximum shear stress', fmt(tm), 'MPa']]
    if (tau > 0) rows.push(['Factor of safety on shear', fmt(tau / tm), ''])
  }

  return (
    <Calc
      title="Solid shaft under bending and torsion"
      note="Maximum shear stress theory: τmax = 16 √(M² + T²) / (π d³). The allowable shear is usually taken as a fraction of the yield strength."
    >
      <div className="eng-inputs">
        <Choice
          label="Calculate"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['diameter', 'Diameter for an allowable stress'],
            ['stress', 'Stress for a given diameter'],
          ]}
        />
        <Num form={form} name="M" label="Bending moment M (N·m)" />
        <Num form={form} name="T" label="Torque T (N·m)" />
        {mode === 'diameter' ? (
          <Num form={form} name="tau" label="Allowable shear τ (MPa)" />
        ) : (
          <>
            <Num form={form} name="d" label="Shaft diameter d (mm)" />
            <Num form={form} name="tau" label="Allowable shear τ (MPa), optional" />
          </>
        )}
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Gears() {
  const form = useForm('machine.gears', { N1: '20', N2: '60', n1: '1500', T1: '10', eta: '0.98' })
  const N1 = form.n('N1')
  const N2 = form.n('N2')
  const n1 = form.n('n1')
  const T1 = form.n('T1')
  const eta = form.n('eta')
  const valid = N1 > 0 && N2 > 0 && n1 >= 0 && T1 >= 0 && eta > 0 && eta <= 1
  const g = valid ? gearTrain({ N1, N2, n1, T1, eta }) : null

  return (
    <Calc title="Two-gear train" note="N1 teeth on the driver, N2 on the driven gear. Torque and power are at the driver's input.">
      <div className="eng-inputs">
        <Num form={form} name="N1" label="Driver teeth N1" />
        <Num form={form} name="N2" label="Driven teeth N2" />
        <Num form={form} name="n1" label="Driver speed (rpm)" />
        <Num form={form} name="T1" label="Driver torque (N·m)" />
        <Num form={form} name="eta" label="Mesh efficiency η" />
      </div>
      {g ? (
        <Results
          rows={[
            ['Speed ratio N2/N1', fmt(g.ratio), ''],
            ['Driven speed', fmt(g.n2), 'rpm'],
            ['Driven torque', fmt(g.T2), 'N·m'],
            ['Power through the driver', fmt(g.power / 1000), 'kW'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive tooth counts, an efficiency above 0 up to 1, and non-negative speed and torque." />
      )}
      {valid && <GearPairDiagram N1={N1} N2={N2} />}
    </Calc>
  )
}

function Fatigue() {
  const form = useForm('machine.fatigue', { sa: '80', sm: '120', Se: '200', Sut: '600' })
  const sa = form.n('sa')
  const sm = form.n('sm')
  const Se = form.n('Se')
  const Sut = form.n('Sut')
  const valid = ok(sa, sm) && sa >= 0 && Se > 0 && Sut > 0
  const r = valid ? fatigueGoodman({ sa, sm, Se, Sut }) : null

  return (
    <Calc
      title="Fatigue safety factor (modified Goodman)"
      note="Any consistent stress unit, e.g. MPa. sa is the alternating stress, sm the mean stress, Se the endurance limit and Sut the ultimate tensile strength."
    >
      <div className="eng-inputs">
        <Num form={form} name="sa" label="Alternating stress sa (MPa)" />
        <Num form={form} name="sm" label="Mean stress sm (MPa)" />
        <Num form={form} name="Se" label="Endurance limit Se (MPa)" />
        <Num form={form} name="Sut" label="Ultimate strength Sut (MPa)" />
      </div>
      <Results
        rows={r && Number.isFinite(r.n) ? [['Safety factor n', fmt(r.n), '']] : []}
        message={valid ? (r && Number.isFinite(r.n) ? '' : 'The mean stress is too high for this strength.') : 'Enter numbers, with Se and Sut above zero.'}
      />
    </Calc>
  )
}

function Fit() {
  const form = useForm('machine.fit', { holeMin: '50.000', holeMax: '50.025', shaftMin: '49.980', shaftMax: '49.991' })
  const holeMin = form.n('holeMin')
  const holeMax = form.n('holeMax')
  const shaftMin = form.n('shaftMin')
  const shaftMax = form.n('shaftMax')
  const valid = ok(holeMin, holeMax, shaftMin, shaftMax) && holeMax >= holeMin && shaftMax >= shaftMin
  const f = valid ? clearanceFit({ holeMin, holeMax, shaftMin, shaftMax }) : null
  const label = f ? (f.type === 'clearance' ? 'Clearance fit' : f.type === 'interference' ? 'Interference fit' : 'Transition fit') : ''

  return (
    <Calc
      title="Hole and shaft fit"
      note="Limits in mm, results in µm. A negative clearance is an interference. Default values give a clearance fit."
    >
      <div className="eng-inputs">
        <Num form={form} name="holeMin" label="Hole lower limit (mm)" />
        <Num form={form} name="holeMax" label="Hole upper limit (mm)" />
        <Num form={form} name="shaftMin" label="Shaft lower limit (mm)" />
        <Num form={form} name="shaftMax" label="Shaft upper limit (mm)" />
      </div>
      {f ? (
        <Results
          rows={[
            ['Minimum clearance', fmt(f.minClearance * 1000), 'µm'],
            ['Maximum clearance', fmt(f.maxClearance * 1000), 'µm'],
            ['Type', label, ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter all four limits, with each upper limit at or above its lower limit." />
      )}
    </Calc>
  )
}

function Tolerances() {
  const form = useForm('machine.tol', { list: '0.1, 0.2, 0.05' })
  const tolerances = form.vals.list
    .split(/[\s,;]+/)
    .filter(Boolean)
    .map(Number)
  const valid = tolerances.length > 0 && tolerances.every((t) => Number.isFinite(t) && t >= 0)
  const s = valid ? toleranceStack({ tolerances }) : null

  return (
    <Calc title="Tolerance stack-up" note="Enter the ± tolerance of each dimension in the chain, in mm, separated by commas.">
      <div className="eng-inputs">
        <label className="eng-field" style={{ gridColumn: '1 / -1' }}>
          <span className="eng-label">Tolerances ± (mm)</span>
          <input type="text" value={form.vals.list} onChange={(e) => form.set('list', e.target.value)} />
        </label>
      </div>
      {s ? (
        <Results
          rows={[
            ['Worst case (all at limit)', fmt(s.worstCase), '± mm'],
            ['Statistical (root sum square)', fmt(s.rss), '± mm'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter one or more non-negative numbers." />
      )}
    </Calc>
  )
}
