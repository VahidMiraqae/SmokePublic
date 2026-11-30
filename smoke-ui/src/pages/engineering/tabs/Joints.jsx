import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import {
  boltPreload,
  jointStiffness,
  boltLoad,
  bearingL10,
  bearingL10h,
  bearingEquivalentLoad,
  fitClearance,
  seFromSut,
  fatigueSafety,
  filletWeld,
  springWahl,
  springRate,
} from '../calc/joints.js'

export default function Joints() {
  return (
    <>
      <Bolt />
      <Bearing />
      <Fits />
      <Fatigue />
      <Weld />
      <Spring />
    </>
  )
}

// Lengths in mm, forces in N, stresses in MPa, torque in N·m.

function Bolt() {
  const form = useForm('joints.bolt', {
    T: '40',
    K: '0.2',
    d: '12',
    At: '84.3',
    Sp: '600',
    E: '207000',
    lb: '30',
    t: '30',
    D: '18',
    P: '10000',
  })
  const T = form.n('T')
  const K = form.n('K')
  const d = form.n('d')
  const At = form.n('At')
  const Sp = form.n('Sp')
  const E = form.n('E')
  const lb = form.n('lb')
  const t = form.n('t')
  const D = form.n('D')
  const P = form.n('P')
  const valid = ok(T, K, d, At, Sp, E, lb, t, D, P) && T > 0 && K > 0 && d > 0 && At > 0 && Sp > 0 && E > 0 && lb > 0 && t > 0 && D > d
  let rows = []
  let message = ''
  if (!valid) {
    message = 'Enter positive T, K, d, At, Sp, E, lb and t, a bearing diameter D above d, and a numeric P.'
  } else {
    const pre = boltPreload({ T, K, d, At, Sp })
    const js = jointStiffness({ E, d, At, lb, t, D })
    const bl = boltLoad({ Fi: pre.Fi, C: js.C, P })
    rows = [
      ['Preload Fi = T / (K d)', fmt(pre.Fi), 'N'],
      ['Proof load Fp = At Sp', fmt(pre.Fp), 'N'],
      ['Bolt stiffness kb', fmt(js.kb), 'N/mm'],
      ['Member stiffness km', fmt(js.km), 'N/mm'],
      ['Load factor C = kb / (kb + km)', fmt(js.C), ''],
      ['Bolt load Fb = Fi + C P', fmt(bl.Fb), 'N'],
      ['Member load Fm = Fi − (1 − C) P', fmt(bl.Fm), 'N'],
      ['Separation load P0 = Fi / (1 − C)', fmt(bl.P0), 'N'],
    ]
    if (bl.separates) message = 'The joint separates under this external load: the member load is zero or negative.'
  }

  return (
    <Calc
      title="Bolted joint: preload, stiffness and load"
      note="Preload from torque, Fi = T / (K d). Frustum (30°) member stiffness km; kb = At E / lb. Inputs in mm, N, MPa; T in N·m."
    >
      <div className="eng-inputs">
        <Num form={form} name="T" label="Tightening torque T (N·m)" />
        <Num form={form} name="K" label="Nut factor K (–)" />
        <Num form={form} name="d" label="Nominal diameter d (mm)" />
        <Num form={form} name="At" label="Tensile stress area At (mm²)" />
        <Num form={form} name="Sp" label="Proof strength Sp (MPa)" />
        <Num form={form} name="E" label="Young's modulus E (MPa)" />
        <Num form={form} name="lb" label="Bolt grip length lb (mm)" />
        <Num form={form} name="t" label="Member thickness t (mm)" />
        <Num form={form} name="D" label="Bearing diameter D (mm)" />
        <Num form={form} name="P" label="External load P (N)" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

const BEARING_TYPES = [
  ['ball', 'Ball bearing'],
  ['roller', 'Roller bearing'],
]

function Bearing() {
  const form = useForm('joints.bearing', { type: 'ball', C: '25000', Fr: '4000', Fa: '0', X: '1', Y: '0', n: '1500' })
  const { type } = form.vals
  const C = form.n('C')
  const Fr = form.n('Fr')
  const Fa = form.n('Fa')
  const X = form.n('X')
  const Y = form.n('Y')
  const n = form.n('n')
  const valid = ok(C, Fr, Fa, X, Y, n) && C > 0 && Fr >= 0 && Fa >= 0 && n > 0
  let rows = []
  let message = ''
  if (!valid) {
    message = 'Enter a positive dynamic capacity C, speed n, and non-negative loads. X and Y are the catalogue factors.'
  } else {
    const { P } = bearingEquivalentLoad({ X, Y, Fr, Fa })
    if (!(P > 0)) message = 'The equivalent load P = X Fr + Y Fa must be positive.'
    else {
      const life = bearingL10({ C, P, type })
      const h = bearingL10h({ L10: life.L10, n })
      rows = [
        ['Equivalent load P = X Fr + Y Fa', fmt(P), 'N'],
        ['Basic rating life L10', fmt(life.L10), 'million rev'],
        ['L10 life at speed L10h', fmt(h.L10h), 'h'],
      ]
    }
  }

  return (
    <Calc
      title="Rolling bearing life (ISO 281)"
      note="L10 = (C / P)^p million revolutions, p = 3 for ball and 10/3 for roller bearings. L10h = 10⁶ L10 / (60 n). X and Y come from the bearing catalogue."
    >
      <div className="eng-inputs">
        <Choice label="Bearing type" value={type} onChange={(v) => form.set('type', v)} options={BEARING_TYPES} />
        <Num form={form} name="C" label="Dynamic capacity C (N)" />
        <Num form={form} name="Fr" label="Radial load Fr (N)" />
        <Num form={form} name="Fa" label="Axial load Fa (N)" />
        <Num form={form} name="X" label="Radial factor X (–)" />
        <Num form={form} name="Y" label="Axial factor Y (–)" />
        <Num form={form} name="n" label="Speed n (rpm)" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

const FIT_SHAFTS = [
  ['g', 'g (clearance)'],
  ['h', 'h (clearance, zero lower limit)'],
]

const FIT_GRADES = [
  ['6', 'IT6 shaft (H7/g6, H7/h6)'],
  ['7', 'IT7 shaft (H7/g7, H7/h7)'],
]

function Fits() {
  const form = useForm('joints.fits', { size: '25', shaft: 'g', grade: '6' })
  const { shaft, grade } = form.vals
  const size = form.n('size')
  const r = ok(size) ? fitClearance({ size, shaft, shaftGrade: Number(grade) }) : null
  let rows = []
  let message = ''
  if (!ok(size) || !(size > 0)) message = 'Enter a positive basic size in mm.'
  else if (!r) message = 'This size is outside 1–500 mm, or the shaft letter is not in the covered subset.'
  else {
    rows = [
      ['Hole limits (H)', `${fmt(r.holeLo)} / ${fmt(r.holeHi)}`, 'mm'],
      ['Shaft limits', `${fmt(r.shLo)} / ${fmt(r.shHi)}`, 'mm'],
      ['Minimum clearance (− = interference)', fmt(r.minClr), 'mm'],
      ['Maximum clearance (− = interference)', fmt(r.maxClr), 'mm'],
    ]
  }

  return (
    <Calc
      title="Fits, hole H7 with shaft g or h (ISO 286)"
      note="Basic size and limits in mm, sizes up to 500 mm. Negative clearance is an interference. Shaft p is not included."
    >
      <div className="eng-inputs">
        <Num form={form} name="size" label="Basic size (mm)" />
        <Choice label="Shaft fundamental deviation" value={shaft} onChange={(v) => form.set('shaft', v)} options={FIT_SHAFTS} />
        <Choice label="Tolerance grade" value={grade} onChange={(v) => form.set('grade', v)} options={FIT_GRADES} />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Fatigue() {
  const form = useForm('joints.fatigue', { Sa: '100', Sm: '200', Sut: '600', Sy: '400', Se: '', ka: '1', kb: '1', kc: '1', kd: '1', ke: '1', kf: '1' })
  const Sa = form.n('Sa')
  const Sm = form.n('Sm')
  const Sut = form.n('Sut')
  const Sy = form.n('Sy')
  const SeIn = form.n('Se')
  const ka = form.n('ka')
  const kb = form.n('kb')
  const kc = form.n('kc')
  const kd = form.n('kd')
  const ke = form.n('ke')
  const kf = form.n('kf')
  const marinOk = ok(ka, kb, kc, kd, ke, kf) && ka > 0 && kb > 0 && kc > 0 && kd > 0 && ke > 0 && kf > 0
  // Se from the Marin factors when no endurance limit is typed in.
  const Se = Number.isFinite(SeIn) && SeIn > 0 ? SeIn : marinOk && Sut > 0 ? seFromSut({ Sut, ka, kb, kc, kd, ke, kf }).Se : NaN
  const valid = ok(Sa, Sm, Sut, Sy, Se) && Sa >= 0 && Sm >= 0 && Sut > 0 && Sy > 0 && Se > 0
  let rows = []
  let message = ''
  if (!valid) message = 'Enter Sa, Sm, Sut and Sy, and either Se or Sut with Marin factors above zero.'
  else {
    const s = fatigueSafety({ Sa, Sm, Se, Sut, Sy })
    rows = [
      ['Endurance limit Se used', fmt(Se), 'MPa'],
      ['Goodman factor of safety', fmt(s.goodman), ''],
      ['Soderberg factor of safety', fmt(s.soderberg), ''],
      ['Gerber factor of safety', fmt(s.gerber), ''],
    ]
  }

  return (
    <Calc
      title="Fatigue safety factors (Goodman, Soderberg, Gerber)"
      note="Sa and Sm are the alternating and mean stress, in MPa. Leave Se blank to use Se = ka kb kc kd ke kf · 0.5 Sut; otherwise Se is used as typed."
    >
      <div className="eng-inputs">
        <Num form={form} name="Sa" label="Alternating stress Sa (MPa)" />
        <Num form={form} name="Sm" label="Mean stress Sm (MPa)" />
        <Num form={form} name="Sut" label="Ultimate strength Sut (MPa)" />
        <Num form={form} name="Sy" label="Yield strength Sy (MPa)" />
        <Num form={form} name="Se" label="Endurance limit Se (MPa, optional)" />
        <Num form={form} name="ka" label="Marin surface factor ka" />
        <Num form={form} name="kb" label="Marin size factor kb" />
        <Num form={form} name="kc" label="Marin load factor kc" />
        <Num form={form} name="kd" label="Marin temperature factor kd" />
        <Num form={form} name="ke" label="Marin reliability factor ke" />
        <Num form={form} name="kf" label="Marin miscellaneous factor kf" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Weld() {
  const form = useForm('joints.weld', { h: '6', L: '100', F: '5000', M: '0', tauAllow: '110' })
  const h = form.n('h')
  const L = form.n('L')
  const F = form.n('F')
  const M = form.n('M')
  const tauAllow = form.n('tauAllow')
  const valid = ok(h, L, F, M, tauAllow) && h > 0 && L > 0 && tauAllow > 0
  const w = valid ? filletWeld({ h, F, M, L, tauAllow }) : null
  let rows = []
  let message = ''
  if (!w) message = 'Enter a positive leg h, weld length L, and allowable shear strength; F and M may be zero.'
  else {
    rows = [
      ['Throat t = 0.707 h', fmt(w.t), 'mm'],
      ['Direct shear τ = F / (t L)', fmt(w.tauDirect), 'MPa'],
      ['Bending shear τb = 6M / (t L²)', fmt(w.tauBend), 'MPa'],
      ['Resultant shear τ', fmt(w.tau), 'MPa'],
      ['Force per unit length F / L', fmt(w.f), 'N/mm'],
      ['Factor of safety', fmt(w.n), ''],
    ]
  }

  return (
    <Calc
      title="Fillet weld: throat and shear"
      note="Throat t = 0.707 h. M is the bending moment about the weld group, in N·mm. The resultant is the root-sum-square of direct and bending shear (approximate)."
    >
      <div className="eng-inputs">
        <Num form={form} name="h" label="Leg size h (mm)" />
        <Num form={form} name="L" label="Weld length L (mm)" />
        <Num form={form} name="F" label="Load F (N)" />
        <Num form={form} name="M" label="Moment M (N·mm)" />
        <Num form={form} name="tauAllow" label="Allowable shear strength (MPa)" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Spring() {
  const form = useForm('joints.spring', { D: '20', d: '2', Na: '10', G: '79300', F: '50' })
  const D = form.n('D')
  const d = form.n('d')
  const Na = form.n('Na')
  const G = form.n('G')
  const F = form.n('F')
  const valid = ok(D, d, Na, G, F) && D > 0 && d > 0 && Na > 0 && G > 0 && D / d > 1
  let rows = []
  let message = ''
  if (!valid) message = 'Enter positive D, d, Na and G, with mean coil diameter D above the wire diameter d, and a numeric F.'
  else {
    const { C, Kw } = springWahl({ D, d })
    const s = springRate({ F, D, d, Na, G, Kw })
    rows = [
      ['Spring index C = D / d', fmt(C), ''],
      ['Wahl factor Kw', fmt(Kw), ''],
      ['Corrected shear stress τ', fmt(s.tau), 'MPa'],
      ['Deflection y', fmt(s.y), 'mm'],
      ['Spring rate k', fmt(s.k), 'N/mm'],
      ['Total coils Nt = Na + 2', fmt(s.Nt), ''],
      ['Solid height Ls = d Nt', fmt(s.Ls), 'mm'],
    ]
  }

  return (
    <Calc
      title="Helical compression spring (Wahl)"
      note="Mean coil diameter D and wire diameter d in mm, G in MPa, F in N, Na active coils, closed and ground ends. Shear stress uses the Wahl factor."
    >
      <div className="eng-inputs">
        <Num form={form} name="D" label="Mean coil diameter D (mm)" />
        <Num form={form} name="d" label="Wire diameter d (mm)" />
        <Num form={form} name="Na" label="Active coils Na (–)" />
        <Num form={form} name="G" label="Shear modulus G (MPa)" />
        <Num form={form} name="F" label="Axial force F (N)" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}
