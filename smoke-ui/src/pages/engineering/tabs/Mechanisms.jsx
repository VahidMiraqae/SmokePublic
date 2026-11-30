import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import Plot from '../plot.jsx'
import { CamDiagram, FourBarDiagram, PlanetaryDiagram, SliderCrankDiagram } from '../diagrams.jsx'
import { arm2FK, arm2IK, arm2Jacobian, camCycloidal, camSHM, fourBar, grashof, planetary, sliderCrank } from '../calc/mechanisms.js'

export default function Mechanisms() {
  return (
    <>
      <FourBar />
      <SliderCrank />
      <CamRise />
      <Planetary />
      <Arm />
    </>
  )
}

// Lengths in m, angles in deg, speeds in rad/s (slider-crank, cam) or rpm (planetary).

const KINDS = ['no full rotation', 'double-crank', 'crank-rocker', 'double-rocker']

function FourBar() {
  const form = useForm('mech.fourbar', { a: '1', b: '3', c: '3', d: '4', theta: '60', branch: '1' })
  const a = form.n('a')
  const b = form.n('b')
  const c = form.n('c')
  const d = form.n('d')
  const theta = form.n('theta')
  const branch = Number(form.vals.branch)
  const lengths = a > 0 && b > 0 && c > 0 && d > 0
  const g = lengths ? grashof({ a, b, c, d }) : null
  const pos = lengths && ok(theta) ? fourBar({ a, b, c, d, thetaDeg: theta, branch }) : null

  let rows = []
  let message = ''
  if (!lengths) message = 'Enter positive link lengths a, b, c and d.'
  else if (!ok(theta)) message = 'Enter a crank angle θ2.'
  else if (!pos.reachable) message = 'The coupler cannot reach the follower at this crank angle. Try another angle or branch.'
  else {
    rows = [
      ['Grashof (s + l ≤ p + q)', g.grashof ? 'Yes' : 'No', ''],
      ['Type', KINDS[g.kind], ''],
      ['Coupler angle θ3', fmt(pos.theta3Deg), 'deg'],
      ['Follower angle θ4', fmt(pos.theta4Deg), 'deg'],
    ]
  }

  return (
    <Calc
      title="Four-bar linkage"
      note="Crank a, coupler b, follower c, ground d. Branch picks one of the two meeting points of coupler and follower: open is the one left of the line from crank tip to follower pivot."
    >
      <div className="eng-inputs">
        <Num form={form} name="a" label="Crank a (m)" />
        <Num form={form} name="b" label="Coupler b (m)" />
        <Num form={form} name="c" label="Follower c (m)" />
        <Num form={form} name="d" label="Ground d (m)" />
        <Num form={form} name="theta" label="Crank angle θ2 (deg)" />
        <Choice
          label="Branch"
          value={form.vals.branch}
          onChange={(v) => form.set('branch', v)}
          options={[
            ['1', 'Open'],
            ['-1', 'Crossed'],
          ]}
        />
      </div>
      <Results rows={rows} message={message} />
      {pos && pos.reachable === 1 && <FourBarDiagram a={a} b={b} c={c} d={d} p={pos} branch={branch} theta={theta} />}
    </Calc>
  )
}

function SliderCrank() {
  const form = useForm('mech.slider', { r: '0.1', l: '0.4', theta: '30', omega: '10' })
  const r = form.n('r')
  const l = form.n('l')
  const theta = form.n('theta')
  const omega = form.n('omega')
  const valid = r > 0 && l > r && ok(theta, omega)
  const s = valid ? sliderCrank({ r, l, thetaDeg: theta, omega }) : null

  return (
    <Calc title="Slider-crank" note="Piston position x from the crank centre, for a crank of radius r and rod length l (l greater than r). Constant crank speed omega.">
      <div className="eng-inputs">
        <Num form={form} name="r" label="Crank radius r (m)" />
        <Num form={form} name="l" label="Rod length l (m)" />
        <Num form={form} name="theta" label="Crank angle θ (deg)" />
        <Num form={form} name="omega" label="Crank speed ω (rad/s)" />
      </div>
      {s ? (
        <Results
          rows={[
            ['Piston position x', fmt(s.x), 'm'],
            ['Piston velocity v', fmt(s.v), 'm/s'],
            ['Piston acceleration', fmt(s.acc), 'm/s²'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter a positive crank radius, a rod length longer than it, and numeric angle and speed." />
      )}
      {valid && <SliderCrankDiagram r={r} l={l} thetaDeg={theta} />}
    </Calc>
  )
}

const CAM_LAWS = {
  shm: camSHM,
  cyc: camCycloidal,
}

function CamRise() {
  const form = useForm('mech.cam', { law: 'shm', h: '0.01', beta: '90', omega: '2', theta: '45' })
  const h = form.n('h')
  const beta = form.n('beta')
  const omega = form.n('omega')
  const theta = form.n('theta')
  const law = CAM_LAWS[form.vals.law]
  const valid = h > 0 && beta > 0 && ok(omega, theta) && theta >= 0 && theta <= beta
  const p = valid ? law({ h, betaDeg: beta, omega, thetaDeg: theta }) : null

  let xs = []
  let ys = []
  if (valid) {
    for (let i = 0; i <= 120; i++) {
      const t = (beta * i) / 120
      xs.push(t)
      ys.push(law({ h, betaDeg: beta, omega, thetaDeg: t }).s)
    }
  }

  return (
    <Calc title="Cam follower rise" note="Rise h over the rise angle β, with cam speed ω. θ is measured from the start of the rise and must lie between 0 and β.">
      <div className="eng-inputs">
        <Choice
          label="Motion law"
          value={form.vals.law}
          onChange={(v) => form.set('law', v)}
          options={[
            ['shm', 'Simple harmonic'],
            ['cyc', 'Cycloidal'],
          ]}
        />
        <Num form={form} name="h" label="Rise h (m)" />
        <Num form={form} name="beta" label="Rise angle β (deg)" />
        <Num form={form} name="omega" label="Cam speed ω (rad/s)" />
        <Num form={form} name="theta" label="Angle within rise θ (deg)" />
      </div>
      {p ? (
        <>
          <Results
            rows={[
              ['Follower displacement s', fmt(p.s), 'm'],
              ['Follower velocity v', fmt(p.v), 'm/s'],
              ['Follower acceleration', fmt(p.acc), 'm/s²'],
            ]}
          />
          <Plot xs={xs} ys={ys} xLabel="θ (deg)" yLabel="s (m)" />
          <CamDiagram h={h} s={p.s} thetaDeg={theta} beta={beta} sAt={(t) => law({ h, betaDeg: beta, omega, thetaDeg: t }).s} />
        </>
      ) : (
        <Results rows={[]} message="Enter a positive rise and rise angle, a cam speed, and an angle from 0 up to β." />
      )}
    </Calc>
  )
}

function Planetary() {
  const form = useForm('mech.planetary', { NS: '30', NR: '90', wS: '100', wR: '0' })
  const NS = form.n('NS')
  const NR = form.n('NR')
  const wS = form.n('wS')
  const wR = form.n('wR')
  const valid = NS > 0 && NR > 0 && ok(wS, wR)
  const p = valid ? planetary({ NS, NR, wS, wR }) : null

  let rows = []
  if (p) {
    rows = [['Carrier speed ω_C', fmt(p.wC), 'rpm'], ['Planet teeth N_P', fmt(p.NP), '']]
    if (!p.planetInt) rows.push(['Warning', 'N_P is not a whole number. Check the sun and ring teeth.', ''])
    if (Number.isFinite(p.ratio)) rows.push(['Carrier to sun speed ratio ω_C / ω_S', fmt(p.ratio), ''])
  }

  return (
    <Calc title="Planetary gear train (Willis)" note="Sun NS, internal ring NR, planets between them. Speeds in rpm, positive in one common direction.">
      <div className="eng-inputs">
        <Num form={form} name="NS" label="Sun teeth N_S" />
        <Num form={form} name="NR" label="Ring teeth N_R" />
        <Num form={form} name="wS" label="Sun speed ω_S (rpm)" />
        <Num form={form} name="wR" label="Ring speed ω_R (rpm)" />
      </div>
      <Results rows={rows} message={valid ? '' : 'Enter positive tooth counts and numeric speeds.'} />
      {valid && NS < NR && <PlanetaryDiagram NS={NS} NR={NR} />}
    </Calc>
  )
}

function Arm() {
  const form = useForm('mech.arm', { L1: '1', L2: '0.8', theta1: '30', theta2: '45', tx: '1.2', ty: '0.9', elbow: '1' })
  const L1 = form.n('L1')
  const L2 = form.n('L2')
  const theta1 = form.n('theta1')
  const theta2 = form.n('theta2')
  const tx = form.n('tx')
  const ty = form.n('ty')
  const links = L1 > 0 && L2 > 0
  const fkOk = links && ok(theta1, theta2)
  const ikOk = links && ok(tx, ty)
  const fk = fkOk ? arm2FK({ L1, L2, theta1Deg: theta1, theta2Deg: theta2 }) : null
  const jac = fkOk ? arm2Jacobian({ L1, L2, theta1Deg: theta1, theta2Deg: theta2 }) : null
  const ik = ikOk ? arm2IK({ L1, L2, x: tx, y: ty, elbow: Number(form.vals.elbow) }) : null

  return (
    <Calc
      title="Planar 2-link arm"
      note="Forward kinematics from the joint angles, the Jacobian determinant (zero means singular), and inverse kinematics for a target (x, y) from the base."
    >
      <div className="eng-inputs">
        <Num form={form} name="L1" label="Link 1 length L1 (m)" />
        <Num form={form} name="L2" label="Link 2 length L2 (m)" />
        <Num form={form} name="theta1" label="Joint angle θ1 (deg)" />
        <Num form={form} name="theta2" label="Joint angle θ2 (deg)" />
      </div>
      <Results
        rows={
          fk
            ? [
                ['Tip x', fmt(fk.x), 'm'],
                ['Tip y', fmt(fk.y), 'm'],
                ['Jacobian determinant', fmt(jac.det), ''],
                ...(Math.abs(jac.det) < 1e-9 ? [['Pose', 'Singular: the arm is straight or folded', '']] : []),
              ]
            : []
        }
        message={fkOk ? '' : 'Enter positive link lengths and numeric joint angles.'}
      />
      <div className="eng-inputs">
        <Num form={form} name="tx" label="Target x (m)" />
        <Num form={form} name="ty" label="Target y (m)" />
        <Choice
          label="Elbow"
          value={form.vals.elbow}
          onChange={(v) => form.set('elbow', v)}
          options={[
            ['1', 'θ2 positive'],
            ['-1', 'θ2 negative'],
          ]}
        />
      </div>
      {ik ? (
        <Results
          rows={
            ik.reachable
              ? [
                  ['Joint angle θ1 (IK)', fmt(ik.theta1Deg), 'deg'],
                  ['Joint angle θ2 (IK)', fmt(ik.theta2Deg), 'deg'],
                ]
              : []
          }
          message={ik.reachable ? '' : 'Target out of reach: its distance from the base must be between |L1 − L2| and L1 + L2.'}
        />
      ) : (
        <Results rows={[]} message="Enter positive link lengths and a numeric target." />
      )}
    </Calc>
  )
}
