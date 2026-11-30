import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import { BeamDiagram, SectionDiagram, VesselDiagram } from '../diagrams.jsx'
import {
  simplySupportedPoint,
  simplySupportedUniform,
  cantileverEndLoad,
  cantileverUniform,
  rectangleSection,
  solidCircleSection,
  hollowCircleSection,
  axialStress,
  bendingStress,
  torsionShear,
  planeStress,
  thinCylinderStress,
  PI,
} from '../calc/statics.js'

const toM = (mm) => mm / 1000
const toMPa = (pa) => pa / 1e6

export default function Statics() {
  return (
    <>
      <Beam />
      <Section />
      <ShaftStress />
      <ThinWall />
    </>
  )
}

const BEAM_CASES = [
  ['ssPoint', 'Simply supported, point load'],
  ['ssUniform', 'Simply supported, uniform load'],
  ['cantEnd', 'Cantilever, end load'],
  ['cantUniform', 'Cantilever, uniform load'],
]

function Beam() {
  const form = useForm('statics.beam', {
    kase: 'ssPoint',
    L: '2',
    a: '0.5',
    P: '1000',
    w: '1000',
    E: '2e11',
    I: '4.1667e-6',
  })
  const { kase } = form.vals
  const L = form.n('L')
  const a = form.n('a')
  const P = form.n('P')
  const w = form.n('w')
  const E = form.n('E')
  const I = form.n('I')
  const pointLoad = kase === 'ssPoint' || kase === 'cantEnd'
  const load = pointLoad ? P : w

  let rows = []
  let message = ''
  if (!(L > 0 && E > 0 && I > 0)) message = 'Enter positive values for L, E and I.'
  else if (!ok(load)) message = 'Enter the load.'
  else if (kase === 'ssPoint' && !(a >= 0 && a <= L)) message = 'The load position a must be between 0 and L.'
  else if (kase === 'ssPoint') {
    const r = simplySupportedPoint({ L, a, P, E, I })
    rows = [
      ['Reaction at A', fmt(r.RA), 'N'],
      ['Reaction at B', fmt(r.RB), 'N'],
      ['Maximum moment', fmt(r.Mmax), 'N·m'],
      ['Deflection under the load', fmt(r.deflectionAtLoad), 'm'],
    ]
  } else if (kase === 'ssUniform') {
    const r = simplySupportedUniform({ L, w, E, I })
    rows = [
      ['Reaction at each support', fmt(r.RA), 'N'],
      ['Maximum moment', fmt(r.Mmax), 'N·m'],
      ['Maximum deflection (midspan)', fmt(r.deflectionMax), 'm'],
    ]
  } else {
    const r = kase === 'cantEnd' ? cantileverEndLoad({ L, P, E, I }) : cantileverUniform({ L, w, E, I })
    rows = [
      ['Reaction at the wall', fmt(r.Rfixed), 'N'],
      ['Moment at the wall', fmt(r.Mmax), 'N·m'],
      ['Tip deflection', fmt(r.deflectionTip), 'm'],
    ]
  }

  return (
    <Calc
      title="Beam reactions, moment and deflection"
      note="Small deflections, linear elastic. For a rectangle, I = b h³ / 12 (see the section tool below)."
    >
      <div className="eng-inputs">
        <Choice label="Case" value={kase} onChange={(v) => form.set('kase', v)} options={BEAM_CASES} />
        <Num form={form} name="L" label="Length L (m)" />
        {kase === 'ssPoint' && <Num form={form} name="a" label="Load position a from A (m)" />}
        {pointLoad ? (
          <Num form={form} name="P" label="Point load P (N)" />
        ) : (
          <Num form={form} name="w" label="Uniform load w (N/m)" />
        )}
        <Num form={form} name="E" label="Young's modulus E (Pa)" />
        <Num form={form} name="I" label="Second moment I (m⁴)" />
      </div>
      <Results rows={rows} message={message} />
      {!message && (
        <BeamDiagram kase={kase} L={L} a={a} P={P} w={w} onMoveLoad={(v) => form.set('a', String(v))} />
      )}
    </Calc>
  )
}

const SHAPES = [
  ['rect', 'Rectangle'],
  ['circle', 'Solid circle'],
  ['hollow', 'Hollow circle'],
]

function Section() {
  const form = useForm('statics.section', { shape: 'rect', b: '50', h: '100', d: '50', D: '60' })
  const { shape } = form.vals
  const b = form.n('b')
  const h = form.n('h')
  const d = form.n('d')
  const D = form.n('D')

  // Results come back in m, m^2, m^3, m^4; show them in mm, mm^2, mm^3, mm^4.
  const rows = []
  let message = ''
  let r = null
  if (shape === 'rect') {
    if (!(b > 0 && h > 0)) message = 'Enter positive b and h.'
    else r = rectangleSection({ b: toM(b), h: toM(h) })
  } else if (shape === 'circle') {
    if (!(d > 0)) message = 'Enter a positive diameter d.'
    else r = solidCircleSection({ d: toM(d) })
  } else if (!(D > 0 && d >= 0 && D > d)) {
    message = 'The outer diameter D must be larger than the inner diameter d.'
  } else {
    r = hollowCircleSection({ D: toM(D), d: toM(d) })
  }
  if (r) {
    rows.push(['Area A', fmt(r.A * 1e6), 'mm²'])
    rows.push(['Second moment I', fmt(r.I * 1e12), 'mm⁴'])
    rows.push(['Section modulus S', fmt(r.S * 1e9), 'mm³'])
    if (r.J !== undefined) rows.push(['Polar moment J', fmt(r.J * 1e12), 'mm⁴'])
  }

  return (
    <Calc title="Section properties" note="About the centroidal axis. Inputs in mm.">
      <div className="eng-inputs">
        <Choice label="Shape" value={shape} onChange={(v) => form.set('shape', v)} options={SHAPES} />
        {shape === 'rect' && (
          <>
            <Num form={form} name="b" label="Width b (mm)" />
            <Num form={form} name="h" label="Height h (mm)" />
          </>
        )}
        {shape === 'circle' && <Num form={form} name="d" label="Diameter d (mm)" />}
        {shape === 'hollow' && (
          <>
            <Num form={form} name="D" label="Outer diameter D (mm)" />
            <Num form={form} name="d" label="Inner diameter d (mm)" />
          </>
        )}
      </div>
      <Results rows={rows} message={message} />
      {!message && <SectionDiagram shape={shape} b={b} h={h} d={d} D={D} />}
    </Calc>
  )
}

function ShaftStress() {
  const form = useForm('statics.shaft', { d: '30', F: '0', M: '100', T: '50', Sy: '250' })
  const d = form.n('d')
  const F = form.n('F')
  const M = form.n('M')
  const T = form.n('T')
  const Sy = form.n('Sy')

  let rows = []
  let message = ''
  if (!(d > 0) || !ok(F, M, T)) {
    message = 'Enter a positive d and numeric F, M and T.'
  } else {
    const dm = toM(d)
    const A = (PI * dm * dm) / 4
    const I = (PI * dm ** 4) / 64
    const J = (PI * dm ** 4) / 32
    const sx = axialStress({ F, A }) + bendingStress({ M, c: dm / 2, I })
    const txy = torsionShear({ T, r: dm / 2, J })
    const s = planeStress({ sx, sy: 0, txy })
    rows = [
      ['Normal stress σx (outer fibre)', fmt(toMPa(sx)), 'MPa'],
      ['Shear stress τxy (outer surface)', fmt(toMPa(txy)), 'MPa'],
      ['Principal stress σ1', fmt(toMPa(s.s1)), 'MPa'],
      ['Principal stress σ2', fmt(toMPa(s.s2)), 'MPa'],
      ['Maximum shear τmax', fmt(toMPa(s.tauMax)), 'MPa'],
      ['von Mises stress σ′', fmt(toMPa(s.vonMises)), 'MPa'],
    ]
    if (Sy > 0) rows.push(['Factor of safety on yield', fmt((Sy * 1e6) / s.vonMises), ''])
  }

  return (
    <Calc
      title="Shaft stress at the outer surface"
      note="Solid circular shaft under axial force F (tension +), bending moment M and torque T. Yield strength Sy is optional."
    >
      <div className="eng-inputs">
        <Num form={form} name="d" label="Diameter d (mm)" />
        <Num form={form} name="F" label="Axial force F (N)" />
        <Num form={form} name="M" label="Bending moment M (N·m)" />
        <Num form={form} name="T" label="Torque T (N·m)" />
        <Num form={form} name="Sy" label="Yield strength Sy (MPa)" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function ThinWall() {
  const form = useForm('statics.vessel', { p: '2', r: '250', t: '6' })
  const p = form.n('p')
  const r = form.n('r')
  const t = form.n('t')

  // Units cancel: p in MPa with r and t in mm gives stress in MPa.
  let rows = []
  let message = ''
  if (!(p >= 0 && r > 0 && t > 0)) message = 'Enter a pressure and positive r and t.'
  else {
    const s = thinCylinderStress({ p, r, t })
    rows = [
      ['Hoop (circumferential) stress', fmt(s.hoop), 'MPa'],
      ['Axial (longitudinal) stress', fmt(s.axial), 'MPa'],
    ]
  }

  return (
    <Calc title="Thin-wall pressure vessel" note="Valid when the wall is thin (t well below r / 10). r is the mean radius.">
      <div className="eng-inputs">
        <Num form={form} name="p" label="Internal pressure p (MPa)" />
        <Num form={form} name="r" label="Mean radius r (mm)" />
        <Num form={form} name="t" label="Wall thickness t (mm)" />
      </div>
      <Results rows={rows} message={message} />
      {message === '' && <VesselDiagram {...thinCylinderStress({ p, r, t })} />}
    </Calc>
  )
}
