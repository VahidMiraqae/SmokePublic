import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import {
  diskClutch,
  filletWeld,
  rivetedJoint,
  boltedJoint,
  lewisStress,
  torsionSpring,
  leafSpring,
} from '../calc/elements2.js'

export default function Elements2() {
  return (
    <>
      <Clutch />
      <Weld />
      <Rivets />
      <Bolted />
      <Gear />
      <TorsionSpr />
      <Leaf />
    </>
  )
}

// SI units (N, m, Pa) unless the label says otherwise.

function Clutch() {
  const form = useForm('elm2.clutch', { mode: 'pressure', ro: '0.1', ri: '0.05', mu: '0.3', F: '1000', n: '1', T: '23' })
  const { mode } = form.vals
  const ro = form.n('ro')
  const ri = form.n('ri')
  const mu = form.n('mu')
  const F = form.n('F')
  const n = form.n('n')
  const T = form.n('T')
  const geomOk = ro > 0 && ri >= 0 && ro > ri && mu > 0 && n > 0

  let rows = []
  let message = ''
  if (!geomOk) message = 'Enter ro > ri ≥ 0, a positive friction coefficient and a positive number of faces.'
  else if (mode === 'torque') {
    if (!(T > 0)) message = 'Enter a positive torque.'
    else {
      const r = diskClutch({ ro, ri, mu, n, T })
      rows = [
        ['Axial force, uniform pressure', fmt(r.pressureForce), 'N'],
        ['Axial force, uniform wear', fmt(r.wearForce), 'N'],
      ]
    }
  } else if (!ok(F) || !(F > 0)) message = 'Enter a positive axial force.'
  else {
    const r = diskClutch({ ro, ri, F, mu, n })
    rows = [
      ['Torque, uniform pressure', fmt(r.pressureTorque), 'N·m'],
      ['Torque, uniform wear', fmt(r.wearTorque), 'N·m'],
    ]
  }

  return (
    <Calc
      title="Disk clutch or brake"
      note="Uniform pressure: T = n μ F (2/3)(ro³ − ri³)/(ro² − ri²). Uniform wear: T = n μ F (ro + ri)/2. Radii in m, force in N."
    >
      <div className="eng-inputs">
        <Choice
          label="Calculate"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['pressure', 'Torque from force'],
            ['torque', 'Force for a torque'],
          ]}
        />
        <Num form={form} name="ro" label="Outside radius ro (m)" />
        <Num form={form} name="ri" label="Inside radius ri (m)" />
        <Num form={form} name="mu" label="Friction coefficient μ" />
        <Num form={form} name="n" label="Friction faces n" />
        {mode === 'torque' ? (
          <Num form={form} name="T" label="Torque T (N·m)" />
        ) : (
          <Num form={form} name="F" label="Axial force F (N)" />
        )}
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Weld() {
  const form = useForm('elm2.weld', { h: '0.006', l: '0.1', n: '1', tau: '100e6' })
  const h = form.n('h')
  const l = form.n('l')
  const n = form.n('n')
  const tau = form.n('tau')
  const valid = h > 0 && l > 0 && n > 0 && tau > 0
  const w = valid ? filletWeld({ h, l, n, tau }) : null

  return (
    <Calc
      title="Fillet weld"
      note="Throat t = 0.707 h. Capacity F = n · 0.707 h l τ, with τ the allowable shear stress in Pa. Leg h and length l in m."
    >
      <div className="eng-inputs">
        <Num form={form} name="h" label="Leg size h (m)" />
        <Num form={form} name="l" label="Weld length l (m)" />
        <Num form={form} name="n" label="Number of welds n" />
        <Num form={form} name="tau" label="Allowable shear τ (Pa)" />
      </div>
      {w ? (
        <Results
          rows={[
            ['Throat t', fmt(w.throat), 'm'],
            ['Capacity per weld', fmt(w.perWeld), 'N'],
            ['Total capacity F', fmt(w.F), 'N'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive leg size, length, number of welds and shear stress." />
      )}
    </Calc>
  )
}

function Rivets() {
  const form = useForm('elm2.rivets', { d: '0.02', n: '3', t: '0.01', w: '0.2', tauA: '60e6', sigmaB: '120e6', sigmaT: '100e6' })
  const d = form.n('d')
  const n = form.n('n')
  const t = form.n('t')
  const w = form.n('w')
  const tauA = form.n('tauA')
  const sigmaB = form.n('sigmaB')
  const sigmaT = form.n('sigmaT')
  const valid = d > 0 && n > 0 && t > 0 && w > n * d && tauA > 0 && sigmaB > 0 && sigmaT > 0
  const r = valid ? rivetedJoint({ d, n, t, w, tauA, sigmaB, sigmaT }) : null
  const names = { shear: 'shear', bearing: 'bearing', tear: 'tearing' }

  return (
    <Calc
      title="Riveted joint"
      note="Shear: n π d²/4 τa. Bearing: n d t σb. Tearing: (w − n d) t σt. The capacity is the smallest of the three. Lengths in m, stresses in Pa."
    >
      <div className="eng-inputs">
        <Num form={form} name="d" label="Rivet diameter d (m)" />
        <Num form={form} name="n" label="Number of rivets n" />
        <Num form={form} name="t" label="Plate thickness t (m)" />
        <Num form={form} name="w" label="Plate width w (m)" />
        <Num form={form} name="tauA" label="Allowable shear τa (Pa)" />
        <Num form={form} name="sigmaB" label="Allowable bearing σb (Pa)" />
        <Num form={form} name="sigmaT" label="Allowable tearing σt (Pa)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Shear capacity', fmt(r.shear), 'N'],
            ['Bearing capacity', fmt(r.bearing), 'N'],
            ['Tearing capacity', fmt(r.tear), 'N'],
            ['Joint capacity', fmt(r.capacity), 'N'],
            ['Governing mode', names[r.governing], ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive values, with plate width w larger than n d." />
      )}
    </Calc>
  )
}

function Bolted() {
  const form = useForm('elm2.bolted', { kb: '1e8', km: '3e8', Fi: '10000', P: '8000' })
  const kb = form.n('kb')
  const km = form.n('km')
  const Fi = form.n('Fi')
  const P = form.n('P')
  const valid = kb > 0 && km > 0 && ok(Fi, P) && Fi >= 0 && P >= 0
  const r = valid ? boltedJoint({ kb, km, Fi, P }) : null

  return (
    <Calc
      title="Bolted joint under external load"
      note="Stiffness ratio C = kb/(kb + km). Bolt load Pb = C P + Fi. Clamping force Fm = Fi − (1 − C) P. Separation when P ≥ Fi/(1 − C). Stiffness in N/m, loads in N."
    >
      <div className="eng-inputs">
        <Num form={form} name="kb" label="Bolt stiffness kb (N/m)" />
        <Num form={form} name="km" label="Member stiffness km (N/m)" />
        <Num form={form} name="Fi" label="Preload Fi (N)" />
        <Num form={form} name="P" label="External load P (N)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Stiffness ratio C', fmt(r.C), ''],
            ['Bolt load Pb', fmt(r.Pb), 'N'],
            ['Clamping force Fm', fmt(r.Fm), 'N'],
            ['Separation load Psep', fmt(r.Psep), 'N'],
            ['Joint separates?', r.separates ? 'Yes' : 'No', ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive stiffnesses and non-negative preload and load." />
      )}
    </Calc>
  )
}

function Gear() {
  const form = useForm('elm2.gear', { mode: 'force', Wt: '1000', T: '50', d: '0.1', F: '20', m: '2', N: '20' })
  const { mode } = form.vals
  const Wt = form.n('Wt')
  const T = form.n('T')
  const d = form.n('d')
  const F = form.n('F')
  const m = form.n('m')
  const N = form.n('N')
  const forceOk = mode === 'force' ? Wt > 0 : T > 0 && d > 0
  const valid = forceOk && F > 0 && m > 0 && N >= 3

  const r = valid ? lewisStress(mode === 'force' ? { Wt, F, m, N } : { T, d, F, m, N }) : null

  return (
    <Calc
      title="Gear tooth bending stress (Lewis)"
      note="Approximate: Y = 0.484 − 2.87/N is a 20° full-depth form factor. σ = Wt/(F m Y), with F and m in mm and σ in MPa. Wt = 2T/d when given torque."
    >
      <div className="eng-inputs">
        <Choice
          label="Input"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['force', 'Transmitted force Wt'],
            ['torque', 'Torque and pitch diameter'],
          ]}
        />
        {mode === 'force' ? (
          <Num form={form} name="Wt" label="Transmitted force Wt (N)" />
        ) : (
          <>
            <Num form={form} name="T" label="Torque T (N·m)" />
            <Num form={form} name="d" label="Pitch diameter d (m)" />
          </>
        )}
        <Num form={form} name="F" label="Face width F (mm)" />
        <Num form={form} name="m" label="Module m (mm)" />
        <Num form={form} name="N" label="Number of teeth N" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Transmitted force Wt', fmt(r.Wt), 'N'],
            ['Form factor Y (approximate)', fmt(r.Y), ''],
            ['Bending stress σ', fmt(r.sigma), 'MPa'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter a positive force or torque with diameter, face width and module, and at least 3 teeth." />
      )}
    </Calc>
  )
}

function TorsionSpr() {
  const form = useForm('elm2.torsion', { d: '0.002', D: '0.016', N: '10', E: '200e9', M: '0.5' })
  const d = form.n('d')
  const D = form.n('D')
  const N = form.n('N')
  const E = form.n('E')
  const M = form.n('M')
  const valid = d > 0 && D > d && N > 0 && E > 0 && ok(M)
  const r = valid ? torsionSpring({ d, D, N, E, M }) : null

  return (
    <Calc
      title="Torsion spring"
      note="C = D/d. Wahl factor Ki = (4C² − C − 1)/(4C(C − 1)). σ = Ki 32 M/(π d³). Rate kθ = E d⁴/(64 D N). Lengths in m, E in Pa, M in N·m."
    >
      <div className="eng-inputs">
        <Num form={form} name="d" label="Wire diameter d (m)" />
        <Num form={form} name="D" label="Mean coil diameter D (m)" />
        <Num form={form} name="N" label="Active coils N" />
        <Num form={form} name="E" label="Young's modulus E (Pa)" />
        <Num form={form} name="M" label="Moment M (N·m)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Spring index C', fmt(r.C), ''],
            ['Wahl factor Ki', fmt(r.Ki), ''],
            ['Bending stress σ', fmt(r.sigma), 'Pa'],
            ['Rate kθ', fmt(r.k), 'N·m/rad'],
            ['Deflection angle', fmt(r.deflectionDeg), '°'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive dimensions, with D larger than d, and a moment." />
      )}
    </Calc>
  )
}

function Leaf() {
  const form = useForm('elm2.leaf', { L: '0.3', b: '0.05', h: '0.01', E: '200e9', F: '500' })
  const L = form.n('L')
  const b = form.n('b')
  const h = form.n('h')
  const E = form.n('E')
  const F = form.n('F')
  const valid = L > 0 && b > 0 && h > 0 && E > 0 && ok(F) && F > 0
  const r = valid ? leafSpring({ L, b, h, E, F }) : null

  return (
    <Calc
      title="Leaf spring (cantilever, end load)"
      note="Constant-thickness cantilever with end load. σ = 6 F L/(b h²), δ = 4 F L³/(E b h³), k = F/δ. Lengths in m, E in Pa, F in N."
    >
      <div className="eng-inputs">
        <Num form={form} name="L" label="Length L (m)" />
        <Num form={form} name="b" label="Width b (m)" />
        <Num form={form} name="h" label="Thickness h (m)" />
        <Num form={form} name="E" label="Young's modulus E (Pa)" />
        <Num form={form} name="F" label="End load F (N)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Bending stress σ', fmt(r.sigma), 'Pa'],
            ['Tip deflection δ', fmt(r.delta * 1000), 'mm'],
            ['Spring rate k', fmt(r.k), 'N/m'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive dimensions, modulus and a positive load." />
      )}
    </Calc>
  )
}
