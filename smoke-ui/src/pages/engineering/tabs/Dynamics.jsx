import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import {
  constantAcceleration,
  projectile,
  circularMotion,
  vibration,
  energy,
  collision,
  inclineBlock,
  rollingDownIncline,
  inertiaSolidCylinder,
  inertiaSolidSphere,
  inertiaThinRod,
  inertiaRodAboutEnd,
} from '../calc/dynamics.js'
import { CircularDiagram, CollisionDiagram, InclineDiagram, MassSpringDiagram, ProjectileDiagram } from '../diagrams.jsx'

export default function Dynamics() {
  return (
    <>
      <Kinematics />
      <Projectile />
      <Circular />
      <Vibration />
      <Collision />
      <Incline />
      <Rolling />
      <Energy />
      <Inertia />
    </>
  )
}

function Kinematics() {
  const form = useForm('dyn.kinematics', { v0: '0', a: '9.80665', t: '3' })
  const v0 = form.n('v0')
  const a = form.n('a')
  const t = form.n('t')
  const valid = ok(v0, a, t) && t >= 0
  const r = valid ? constantAcceleration({ v0, a, t }) : null

  return (
    <Calc title="Constant acceleration" note="Straight-line motion. Use a negative a to decelerate.">
      <div className="eng-inputs">
        <Num form={form} name="v0" label="Initial velocity v0 (m/s)" />
        <Num form={form} name="a" label="Acceleration a (m/s²)" />
        <Num form={form} name="t" label="Time t (s)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Final velocity v', fmt(r.v), 'm/s'],
            ['Displacement s', fmt(r.s), 'm'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter numbers. Time must not be negative." />
      )}
    </Calc>
  )
}

function Projectile() {
  const form = useForm('dyn.projectile', { v0: '20', angle: '45', g: '9.80665' })
  const v0 = form.n('v0')
  const angle = form.n('angle')
  const g = form.n('g')
  const valid = ok(v0, angle, g) && v0 >= 0 && g > 0
  const r = valid ? projectile({ v0, angleDeg: angle, g }) : null

  return (
    <Calc title="Projectile from ground level" note="No air drag. Launch and landing at the same height.">
      <div className="eng-inputs">
        <Num form={form} name="v0" label="Launch speed v0 (m/s)" />
        <Num form={form} name="angle" label="Launch angle θ (deg)" />
        <Num form={form} name="g" label="Gravity g (m/s²)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Range', fmt(r.range), 'm'],
            ['Maximum height', fmt(r.maxHeight), 'm'],
            ['Flight time', fmt(r.flightTime), 's'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter a speed of zero or more and a positive g." />
      )}
      {r && r.range > 0 && r.maxHeight > 0 && angle > 0 && angle < 90 && (
        <ProjectileDiagram v0={v0} angleDeg={angle} g={g} {...r} />
      )}
    </Calc>
  )
}

function Circular() {
  const form = useForm('dyn.circular', { r: '0.5', v: '3' })
  const r = form.n('r')
  const v = form.n('v')
  const valid = r > 0 && ok(v) && v > 0
  const c = valid ? circularMotion({ r, v }) : null

  return (
    <Calc title="Circular motion" note="Uniform motion on a circle of radius r.">
      <div className="eng-inputs">
        <Num form={form} name="r" label="Radius r (m)" />
        <Num form={form} name="v" label="Speed v (m/s)" />
      </div>
      {c ? (
        <Results
          rows={[
            ['Angular velocity ω', fmt(c.omega), 'rad/s'],
            ['Speed', fmt(c.rpm), 'rpm'],
            ['Period T', fmt(c.period), 's'],
            ['Centripetal acceleration', fmt(c.centripetal), 'm/s²'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter a positive radius and speed." />
      )}
      {c && <CircularDiagram r={r} v={v} a={c.centripetal} />}
    </Calc>
  )
}

function Vibration() {
  const form = useForm('dyn.vibration', { m: '2', k: '800', c: '4' })
  const m = form.n('m')
  const k = form.n('k')
  const c = form.n('c')
  const valid = m > 0 && k > 0 && ok(c) && c >= 0
  const v = valid ? vibration({ m, k, c }) : null

  let rows = []
  let message = ''
  if (!v) message = 'Enter positive m and k, and a damping c of zero or more.'
  else {
    rows = [
      ['Natural frequency fn', fmt(v.fn), 'Hz'],
      ['Natural angular frequency ωn', fmt(v.wn), 'rad/s'],
      ['Damping ratio ζ', fmt(v.zeta), ''],
    ]
    if (v.zeta < 1) {
      rows.push(['Damped frequency ωd', fmt(v.wd), 'rad/s'])
      rows.push(['Log decrement δ', fmt(v.logDecrement), ''])
    } else {
      rows.push(['Motion', 'Overdamped, no oscillation', ''])
    }
  }

  return (
    <Calc title="Spring–mass–damper vibration" note="Single degree of freedom. k in N/m, c in N·s/m.">
      <div className="eng-inputs">
        <Num form={form} name="m" label="Mass m (kg)" />
        <Num form={form} name="k" label="Stiffness k (N/m)" />
        <Num form={form} name="c" label="Damping c (N·s/m)" />
      </div>
      <Results rows={rows} message={message} />
      {v && <MassSpringDiagram m={m} k={k} c={c} wn={v.wn} zeta={v.zeta} />}
    </Calc>
  )
}

function Collision() {
  const form = useForm('dyn.collision', { m1: '2', v1: '3', m2: '1', v2: '-1', e: '0.8' })
  const m1 = form.n('m1')
  const v1 = form.n('v1')
  const m2 = form.n('m2')
  const v2 = form.n('v2')
  const e = form.n('e')
  const valid = m1 > 0 && m2 > 0 && ok(v1, v2) && e >= 0 && e <= 1
  const c = valid ? collision({ m1, v1, m2, v2, e }) : null

  return (
    <Calc title="Collision of two bodies (1D)" note="e = 1 is perfectly elastic, e = 0 is perfectly inelastic. Velocities are signed along one axis.">
      <div className="eng-inputs">
        <Num form={form} name="m1" label="Mass 1 m1 (kg)" />
        <Num form={form} name="v1" label="Velocity 1 before (m/s)" />
        <Num form={form} name="m2" label="Mass 2 m2 (kg)" />
        <Num form={form} name="v2" label="Velocity 2 before (m/s)" />
        <Num form={form} name="e" label="Restitution e (0 to 1)" />
      </div>
      {c ? (
        <Results
          rows={[
            ['Velocity 1 after', fmt(c.v1f), 'm/s'],
            ['Velocity 2 after', fmt(c.v2f), 'm/s'],
            ['Kinetic energy lost', fmt(c.lostEnergy), 'J'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive masses, velocities, and e between 0 and 1." />
      )}
      {c && <CollisionDiagram m1={m1} v1={v1} m2={m2} v2={v2} v1f={c.v1f} v2f={c.v2f} />}
    </Calc>
  )
}

function Incline() {
  const form = useForm('dyn.incline', { theta: '30', muS: '0.3', muK: '0.25' })
  const theta = form.n('theta')
  const muS = form.n('muS')
  const muK = form.n('muK')
  const valid = ok(theta, muS, muK) && theta > 0 && theta < 90 && muS >= 0 && muK >= 0
  const r = valid ? inclineBlock({ thetaDeg: theta, muS, muK }) : null

  return (
    <Calc title="Block on an incline with friction" note="The block slides when tan θ is greater than μs. Once sliding, friction uses μk.">
      <div className="eng-inputs">
        <Num form={form} name="theta" label="Incline angle θ (deg)" />
        <Num form={form} name="muS" label="Static friction μs" />
        <Num form={form} name="muK" label="Kinetic friction μk" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Slides?', r.slides ? 'Yes' : 'No', ''],
            ['Angle of repose', fmt(r.angleOfRepose), 'deg'],
            ['Acceleration down the slope', fmt(r.acceleration), 'm/s²'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter an angle between 0 and 90 deg, and non-negative friction values." />
      )}
      {r && <InclineDiagram thetaDeg={theta} slides={r.slides} />}
    </Calc>
  )
}

const BODIES = [
  ['cyl', 'Solid cylinder (I = ½ m r²)', 0.5],
  ['sph', 'Solid sphere (I = ⅖ m r²)', 0.4],
  ['hoop', 'Thin ring or hoop (I = m r²)', 1],
]

function Rolling() {
  const form = useForm('dyn.rolling', { theta: '30', body: 'cyl', L: '2' })
  const theta = form.n('theta')
  const L = form.n('L')
  const factor = BODIES.find(([v]) => v === form.vals.body)[2]
  const valid = ok(theta, L) && theta > 0 && theta < 90 && L > 0
  const r = valid ? rollingDownIncline({ thetaDeg: theta, inertiaFactor: factor }) : null

  return (
    <Calc title="Rolling down an incline" note="Rolling without slipping. The rolling body's acceleration is less than a sliding block's.">
      <div className="eng-inputs">
        <Choice label="Body" value={form.vals.body} onChange={(v) => form.set('body', v)} options={BODIES.map(([v, t]) => [v, t])} />
        <Num form={form} name="theta" label="Incline angle θ (deg)" />
        <Num form={form} name="L" label="Distance down the slope L (m)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Acceleration down the slope', fmt(r.acceleration), 'm/s²'],
            ['Time to roll distance L (from rest)', fmt(Math.sqrt((2 * L) / r.acceleration)), 's'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter an angle between 0 and 90 deg, and a positive distance." />
      )}
      {r && <InclineDiagram thetaDeg={theta} ball />}
    </Calc>
  )
}

function Energy() {
  const form = useForm('dyn.energy', { m: '2', v: '3', h: '1' })
  const m = form.n('m')
  const v = form.n('v')
  const h = form.n('h')
  const valid = m >= 0 && ok(v, h)
  const e = valid ? energy({ m, v, h }) : null

  return (
    <Calc title="Kinetic and potential energy" note="Potential energy is measured from the reference height where h = 0.">
      <div className="eng-inputs">
        <Num form={form} name="m" label="Mass m (kg)" />
        <Num form={form} name="v" label="Speed v (m/s)" />
        <Num form={form} name="h" label="Height h (m)" />
      </div>
      {e ? (
        <Results
          rows={[
            ['Kinetic energy', fmt(e.kinetic), 'J'],
            ['Potential energy (gravity)', fmt(e.potential), 'J'],
            ['Total', fmt(e.kinetic + e.potential), 'J'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter a mass of zero or more and numeric v and h." />
      )}
    </Calc>
  )
}

const SHAPES_I = [
  ['cyl', 'Solid cylinder, about its axis'],
  ['sph', 'Solid sphere, about a diameter'],
  ['ring', 'Thin ring, about its axis'],
  ['rod', 'Thin rod, about its centre'],
  ['rodEnd', 'Thin rod, about one end'],
]

function Inertia() {
  const form = useForm('dyn.inertia', { shape: 'cyl', m: '2', r: '0.1', L: '1' })
  const { shape } = form.vals
  const m = form.n('m')
  const r = form.n('r')
  const L = form.n('L')
  const isRod = shape === 'rod' || shape === 'rodEnd'

  let I = NaN
  if (m > 0) {
    if (shape === 'cyl') I = r > 0 ? inertiaSolidCylinder({ m, r }) : NaN
    else if (shape === 'sph') I = r > 0 ? inertiaSolidSphere({ m, r }) : NaN
    else if (shape === 'ring') I = r > 0 ? m * r * r : NaN
    else if (shape === 'rod') I = L > 0 ? inertiaThinRod({ m, L }) : NaN
    else I = L > 0 ? inertiaRodAboutEnd({ m, L }) : NaN
  }

  return (
    <Calc title="Moment of inertia" note="About the axis named in the list, through the centre of mass unless marked as the end of a rod.">
      <div className="eng-inputs">
        <Choice label="Shape" value={shape} onChange={(v) => form.set('shape', v)} options={SHAPES_I} />
        <Num form={form} name="m" label="Mass m (kg)" />
        {isRod ? (
          <Num form={form} name="L" label="Length L (m)" />
        ) : (
          <Num form={form} name="r" label="Radius r (m)" />
        )}
      </div>
      <Results rows={[['Moment of inertia I', fmt(I), 'kg·m²']]} message={Number.isFinite(I) ? '' : 'Enter a positive mass and size.'} />
    </Calc>
  )
}
