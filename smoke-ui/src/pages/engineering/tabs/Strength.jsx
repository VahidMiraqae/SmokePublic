import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import {
  columnBuckling,
  ktPlateHole,
  ktEllipse,
  peakStress,
  fatigueKf,
  hertzSphere,
  hertzCylinder,
  stressIntensity,
  criticalCrack,
  fractureSafety,
  lame,
  indeterminateBeam,
  solveTruss,
  castiglianoCantilever,
  castiglianoSimply,
} from '../calc/strength.js'

export default function Strength() {
  return (
    <>
      <Column />
      <StressConcentration />
      <Contact />
      <Fracture />
      <Cylinder />
      <Beams />
      <Truss />
      <Deflection />
    </>
  )
}

// SI units throughout: m, N, Pa. Stresses are shown in MPa.

const K_OPTIONS = [
  ['2', 'Fixed-free (K = 2.0)'],
  ['1', 'Pinned-pinned (K = 1.0)'],
  ['0.7', 'Fixed-pinned (K = 0.7)'],
  ['0.5', 'Fixed-fixed (K = 0.5)'],
]

function Column() {
  const form = useForm('str.column', { E: '200e9', Sy: '250e6', L: '3', K: '1', A: '0.0019635', I: '3.0680e-7', P: '20000' })
  const E = form.n('E')
  const Sy = form.n('Sy')
  const L = form.n('L')
  const K = Number(form.vals.K)
  const A = form.n('A')
  const I = form.n('I')
  const P = form.n('P')
  const valid = E > 0 && Sy > 0 && L > 0 && A > 0 && I > 0
  const c = valid ? columnBuckling({ E, Sy, L, K, A, I, P }) : null

  return (
    <Calc
      title="Column buckling"
      note="r = √(I/A), slenderness KL/r. Euler if KL/r > Cc = √(2π²E/Sy), otherwise Johnson. Default is a 50 mm solid round, pinned at both ends, 3 m long."
    >
      <div className="eng-inputs">
        <Num form={form} name="E" label="Young's modulus E (Pa)" />
        <Num form={form} name="Sy" label="Yield strength Sy (Pa)" />
        <Num form={form} name="L" label="Column length L (m)" />
        <Choice label="End condition" value={form.vals.K} onChange={(v) => form.set('K', v)} options={K_OPTIONS} />
        <Num form={form} name="A" label="Area A (m²)" />
        <Num form={form} name="I" label="Second moment I (m⁴)" />
        <Num form={form} name="P" label="Applied load P (N), optional" />
      </div>
      <Results
        rows={
          c
            ? [
                ['Radius of gyration r', fmt(c.r), 'm'],
                ['Slenderness KL/r', fmt(c.slenderness), ''],
                ['Transition slenderness Cc', fmt(c.Cc), ''],
                ['Method', c.method, ''],
                ['Critical load Pcr', fmt(c.Pcr), 'N'],
                ...(c.fos > 0 ? [['Factor of safety Pcr / P', fmt(c.fos), '']] : []),
              ]
            : []
        }
        message={valid ? '' : 'Enter positive E, Sy, L, A and I.'}
      />
    </Calc>
  )
}

// Kt and the peak stress for a plate hole or ellipse. sigma is the nominal stress in MPa.
function stressRows(Kt, sigma) {
  const rows = [['Stress concentration Kt (approx.)', fmt(Kt), '']]
  if (ok(sigma) && sigma >= 0) rows.push(['Peak stress Kt × σnom', fmt(peakStress({ Kt, sigmaNom: sigma })), 'MPa'])
  return rows
}

function StressConcentration() {
  const form = useForm('str.kt', { mode: 'hole', d: '10', w: '50', a: '5', b: '2', Kt: '2.5', q: '0.8', sigma: '100' })
  const { mode } = form.vals
  const d = form.n('d')
  const w = form.n('w')
  const a = form.n('a')
  const b = form.n('b')
  const q = form.n('q')
  const sigma = form.n('sigma')

  const Kt = form.n('Kt')
  let rows = []
  let message = ''
  if (mode === 'hole') {
    if (!(d > 0 && w > d)) message = 'Enter a hole diameter d smaller than the plate width w.'
    else rows = stressRows(ktPlateHole({ d, w }), sigma)
  } else if (mode === 'ellipse') {
    if (!(a > 0 && b > 0)) message = 'Enter positive semi-axes a and b.'
    else rows = stressRows(ktEllipse({ a, b }), sigma)
  } else if (!(Kt >= 1 && q >= 0 && q <= 1)) {
    message = 'Enter Kt of 1 or more and a notch sensitivity q between 0 and 1.'
  } else {
    rows = [['Fatigue stress concentration Kf', fmt(fatigueKf({ Kt, q })), '']]
  }

  return (
    <Calc
      title="Stress concentration (approximate)"
      note="Plate with a central hole in tension: Kt = 3 − 3.13(d/w) + 3.66(d/w)² − 1.53(d/w)³. Elliptical hole in an infinite plate: Kt = 1 + 2a/b, a across the load, b along it. Fatigue: Kf = 1 + q(Kt − 1)."
    >
      <div className="eng-inputs">
        <Choice
          label="Case"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['hole', 'Plate with central hole'],
            ['ellipse', 'Elliptical hole, infinite plate'],
            ['notch', 'Fatigue Kf from Kt and q'],
          ]}
        />
        {mode === 'hole' && (
          <>
            <Num form={form} name="d" label="Hole diameter d (mm)" />
            <Num form={form} name="w" label="Plate width w (mm)" />
          </>
        )}
        {mode === 'ellipse' && (
          <>
            <Num form={form} name="a" label="Semi-axis across the load a (mm)" />
            <Num form={form} name="b" label="Semi-axis along the load b (mm)" />
          </>
        )}
        {mode === 'notch' && (
          <>
            <Num form={form} name="Kt" label="Theoretical Kt" />
            <Num form={form} name="q" label="Notch sensitivity q (0 to 1)" />
          </>
        )}
        <Num form={form} name="sigma" label="Nominal stress σnom (MPa), optional" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Contact() {
  const form = useForm('str.hertz', { mode: 'sphere', F: '1000', R1: '10', R2: '0', L: '50', E1: '200', E2: '200', v1: '0.3', v2: '0.3' })
  const { mode } = form.vals
  const F = form.n('F')
  const R1 = form.n('R1')
  const R2 = form.n('R2')
  const L = form.n('L')
  const E1 = form.n('E1')
  const E2 = form.n('E2')
  const v1 = form.n('v1')
  const v2 = form.n('v2')
  // Inputs: F (N), radii and length (mm), moduli (GPa). R = 0 means a flat surface.
  const base = F > 0 && R1 >= 0 && R2 >= 0 && E1 > 0 && E2 > 0 && v1 > -1 && v1 < 0.5 && v2 > -1 && v2 < 0.5 && (R1 > 0 || R2 > 0)
  let rows = []
  let message = ''
  if (!base) message = 'Enter F > 0, moduli > 0, Poisson ratios below 0.5, and at least one radius above 0 (0 means flat).'
  else if (mode === 'sphere') {
    const h = hertzSphere({ F, R1: R1 / 1000, R2: R2 / 1000, E1: E1 * 1e9, E2: E2 * 1e9, v1, v2 })
    rows = [
      ['Contact radius a', fmt(h.a * 1000), 'mm'],
      ['Maximum pressure pmax', fmt(h.pmax / 1e6), 'MPa'],
    ]
  } else if (!(L > 0)) {
    message = 'Enter a positive cylinder length L.'
  } else {
    const h = hertzCylinder({ F, L: L / 1000, R1: R1 / 1000, R2: R2 / 1000, E1: E1 * 1e9, E2: E2 * 1e9, v1, v2 })
    rows = [
      ['Half contact width b', fmt(h.b * 1000), 'mm'],
      ['Maximum pressure pmax', fmt(h.pmax / 1e6), 'MPa'],
    ]
  }

  return (
    <Calc
      title="Hertz contact stress"
      note="Elastic contact, frictionless. Sphere: a = (3F R*/(4E*))^(1/3), pmax = 3F/(2πa²). Cylinders of length L: b = √(4F R*/(πLE*)), pmax = 2F/(πbL). 1/R* = 1/R1 + 1/R2, 1/E* = (1−ν1²)/E1 + (1−ν2²)/E2."
    >
      <div className="eng-inputs">
        <Choice
          label="Contact"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['sphere', 'Sphere on sphere or flat'],
            ['cylinder', 'Parallel cylinders'],
          ]}
        />
        <Num form={form} name="F" label="Load F (N)" />
        <Num form={form} name="R1" label="Radius R1 (mm), 0 = flat" />
        <Num form={form} name="R2" label="Radius R2 (mm), 0 = flat" />
        {mode === 'cylinder' && <Num form={form} name="L" label="Cylinder length L (mm)" />}
        <Num form={form} name="E1" label="Modulus E1 (GPa)" />
        <Num form={form} name="E2" label="Modulus E2 (GPa)" />
        <Num form={form} name="v1" label="Poisson's ratio ν1" />
        <Num form={form} name="v2" label="Poisson's ratio ν2" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Fracture() {
  const form = useForm('str.fracture', { Y: '1', sigma: '200', a: '5', KIC: '50' })
  const Y = form.n('Y')
  const sigma = form.n('sigma')
  const a = form.n('a')
  const KIC = form.n('KIC')
  const valid = Y > 0 && sigma > 0 && a >= 0 && KIC > 0 && ok(Y, sigma, a, KIC)
  let rows = []
  if (valid) {
    const KI = stressIntensity({ Y, sigma: sigma * 1e6, a: a / 1000 })
    const ac = criticalCrack({ Y, sigma: sigma * 1e6, KIC: KIC * 1e6 })
    rows = [
      ['Stress intensity K_I', fmt(KI / 1e6), 'MPa√m'],
      ['Critical crack length a_c', fmt(ac * 1000), 'mm'],
      ['Safety factor n = K_IC / K_I', fmt(fractureSafety({ KIC: KIC * 1e6, KI })), ''],
    ]
  }

  return (
    <Calc
      title="Fracture: stress intensity and critical crack"
      note="K_I = Y σ √(πa), a_c = (1/π)(K_IC / (Y σ))², n = K_IC / K_I. Y = 1 is a centre crack in an infinite plate. Crack length a in mm, stress in MPa, K_IC in MPa√m."
    >
      <div className="eng-inputs">
        <Num form={form} name="Y" label="Geometry factor Y" />
        <Num form={form} name="sigma" label="Applied stress σ (MPa)" />
        <Num form={form} name="a" label="Crack half-length a (mm)" />
        <Num form={form} name="KIC" label="Fracture toughness K_IC (MPa√m)" />
      </div>
      <Results rows={rows} message={valid ? '' : 'Enter a positive Y, stress and K_IC, and a crack length of zero or more.'} />
    </Calc>
  )
}

function Cylinder() {
  const form = useForm('str.lame', { pi: '10', po: '0', ri: '50', ro: '75', r: '60' })
  const pi = form.n('pi')
  const po = form.n('po')
  const ri = form.n('ri')
  const ro = form.n('ro')
  const r = form.n('r')
  const valid = ok(pi, po, ri, ro, r) && ri > 0 && ro > ri && r >= ri && r <= ro
  const s = valid ? lame({ pi, po, ri, ro, r }) : null

  return (
    <Calc
      title="Thick-walled cylinder (Lamé)"
      note="Tension positive. σr = A − B/r², σθ = A + B/r², A = (pi ri² − po ro²)/(ro² − ri²), B = (pi − po) ri² ro²/(ro² − ri²). Pressures in MPa, radii in mm, r between ri and ro."
    >
      <div className="eng-inputs">
        <Num form={form} name="pi" label="Inner pressure pi (MPa)" />
        <Num form={form} name="po" label="Outer pressure po (MPa)" />
        <Num form={form} name="ri" label="Inner radius ri (mm)" />
        <Num form={form} name="ro" label="Outer radius ro (mm)" />
        <Num form={form} name="r" label="Radius r to check (mm)" />
      </div>
      <Results
        rows={
          s
            ? [
                ['Radial stress σr', fmt(s.sigmaR), 'MPa'],
                ['Hoop stress σθ', fmt(s.sigmaTheta), 'MPa'],
                ['Maximum shear (σθ − σr)/2', fmt(s.tauMax), 'MPa'],
              ]
            : []
        }
        message={valid ? '' : 'Enter radii with 0 < ri < ro, and r between ri and ro.'}
      />
    </Calc>
  )
}

const BEAM_CASES = [
  ['ffPoint', 'Fixed-fixed, centre load P'],
  ['ffUniform', 'Fixed-fixed, uniform load w'],
  ['pcUniform', 'Propped cantilever, uniform load w'],
  ['pcPoint', 'Propped cantilever, centre load P'],
]

function Beams() {
  const form = useForm('str.beam', { kind: 'ffPoint', E: '200', I: '8.33e-6', L: '4', load: '10000' })
  const { kind } = form.vals
  const E = form.n('E')
  const I = form.n('I')
  const L = form.n('L')
  const load = form.n('load')
  const valid = E > 0 && I > 0 && L > 0 && ok(load)
  const isUniform = kind === 'ffUniform' || kind === 'pcUniform'
  // Inputs: E in GPa, I in m⁴, L in m, load in N (point) or N/m (uniform).
  const b = valid ? indeterminateBeam({ kind, E: E * 1e9, I, L, load }) : null

  let rows = []
  if (b) {
    rows = [
      ['Reaction at A', fmt(b.RA), 'N'],
      ['Reaction at B', fmt(b.RB), 'N'],
      ['Moment at A', fmt(b.MA), 'N·m'],
    ]
    if (kind === 'ffPoint' || kind === 'ffUniform') rows.push(['Moment at B', fmt(b.MB), 'N·m'])
    if (Number.isFinite(b.MCentre)) rows.push(['Moment at centre', fmt(b.MCentre), 'N·m'])
    rows.push([kind === 'pcUniform' ? 'Maximum deflection (about)' : 'Deflection', fmt(b.delta), 'm'])
  }

  return (
    <Calc
      title="Statically indeterminate beams"
      note="Uniform EI. Fixed-fixed centre load: M = PL/8, δ = PL³/(192EI). Fixed-fixed uniform: M = wL²/12, centre wL²/24, δ = wL⁴/(384EI). Propped cantilever (fixed A, roller B), uniform: R_B = 3wL/8, M_A = wL²/8, δ ≈ wL⁴/(185EI). Propped, centre load: R_B = 5P/16, M_A = 3PL/16, δ under load = 7PL³/(768EI)."
    >
      <div className="eng-inputs">
        <Choice label="Case" value={kind} onChange={(v) => form.set('kind', v)} options={BEAM_CASES} />
        <Num form={form} name="E" label="Young's modulus E (GPa)" />
        <Num form={form} name="I" label="Second moment I (m⁴)" />
        <Num form={form} name="L" label="Span L (m)" />
        <Num form={form} name="load" label={isUniform ? 'Uniform load w (N/m)' : 'Centre load P (N)'} />
      </div>
      <Results rows={rows} message={valid ? '' : 'Enter positive E, I and L, and a numeric load.'} />
    </Calc>
  )
}

const TRUSS_NODES = '0 0\n4 0\n2 3'
const TRUSS_MEMBERS = '1 2 0.001 200e9\n2 3 0.001 200e9\n3 1 0.001 200e9'
const TRUSS_SUPPORTS = '1 xy\n2 y'
const TRUSS_LOADS = '3 0 -10000'

// Each non-blank line is a list of numbers, split on spaces or commas.
function parseLines(text) {
  return text
    .split('\n')
    .map((l) => l.trim())
    .filter(Boolean)
    .map((l) => l.split(/[\s,]+/).map(Number))
}

function Truss() {
  const form = useForm('str.truss', { nodes: TRUSS_NODES, members: TRUSS_MEMBERS, supports: TRUSS_SUPPORTS, loads: TRUSS_LOADS })
  const { nodes, members, supports, loads } = form.vals
  let rows = []
  let message = ''
  try {
    const nodeList = parseLines(nodes)
    const memberList = parseLines(members)
    const loadList = parseLines(loads)
    const supportList = supports
      .split('\n')
      .map((l) => l.trim().split(/[\s,]+/))
      .filter((p) => p[0] !== '')
    const bad = (xs) => xs.some((v) => !Number.isFinite(v))
    if (nodeList.length < 2 || nodeList.some((p) => p.length !== 2 || bad(p))) {
      message = 'Nodes: one line per node, "x y" in m.'
    } else if (memberList.some((p) => p.length !== 4 || bad(p))) {
      message = 'Members: one line per member, "i j A E" (1-based nodes, m², Pa).'
    } else if (loadList.some((p) => p.length !== 3 || bad(p))) {
      message = 'Loads: one line per load, "node Fx Fy" (N).'
    } else if (supportList.some((p) => p.length !== 2 || !Number.isFinite(Number(p[0])) || !['x', 'y', 'xy'].includes(p[1]))) {
      message = 'Supports: one line per support, "node x", "node y" or "node xy".'
    } else {
      const N = nodeList.length
      const inRange = (k) => Number.isInteger(k) && k >= 1 && k <= N
      if (memberList.some((p) => !inRange(p[0]) || !inRange(p[1]) || p[0] === p[1] || !(p[2] > 0) || !(p[3] > 0))) {
        message = 'Members need two different nodes in range, with A and E above zero.'
      } else if (loadList.some((p) => !inRange(p[0]))) {
        message = 'Each load must name a node in range.'
      } else if (supportList.some((p) => !inRange(Number(p[0])))) {
        message = 'Each support must name a node in range.'
      } else {
        const t = solveTruss({
          nodes: nodeList,
          members: memberList.map(([i, j, A, E]) => ({ i: i - 1, j: j - 1, A, E })),
          supports: supportList.map(([n, dofs]) => ({ node: Number(n) - 1, dofs })),
          loads: loadList.map(([n, fx, fy]) => [n - 1, fx, fy]),
        })
        rows = memberList.map(([i, j], e) => [`Member ${i}–${j} force`, fmt(t.N[e]), 'N'])
        for (const r of t.reactions) {
          const node = Math.floor(r.dof / 2) + 1
          rows.push([`Reaction at node ${node} ${r.dof % 2 === 0 ? 'x' : 'y'}`, fmt(r.value), 'N'])
        }
        const sumFx = loadList.reduce((s, p) => s + p[1], 0) + t.reactions.filter((r) => r.dof % 2 === 0).reduce((s, r) => s + r.value, 0)
        const sumFy = loadList.reduce((s, p) => s + p[2], 0) + t.reactions.filter((r) => r.dof % 2 === 1).reduce((s, r) => s + r.value, 0)
        rows.push(['Equilibrium check ΣFx, ΣFy', `${fmt(sumFx)}, ${fmt(sumFy)}`, 'N (zero when balanced)'])
      }
    }
  } catch (e) {
    message = e.message
  }

  return (
    <Calc
      title="Plane truss (pin-jointed)"
      note="Enter one item per line. Nodes: x y (m). Members: i j A E (1-based nodes, m², Pa). Supports: node x, node y or node xy. Loads: node Fx Fy (N). Member force is positive in tension."
    >
      <div className="eng-inputs">
        <label className="eng-field eng-wide" style={{ gridColumn: '1 / -1' }}>
          <span className="eng-label">Nodes (x y, m)</span>
          <textarea rows={3} value={form.vals.nodes} onChange={(e) => form.set('nodes', e.target.value)} />
        </label>
        <label className="eng-field eng-wide" style={{ gridColumn: '1 / -1' }}>
          <span className="eng-label">Members (i j A E)</span>
          <textarea rows={3} value={form.vals.members} onChange={(e) => form.set('members', e.target.value)} />
        </label>
        <label className="eng-field eng-wide" style={{ gridColumn: '1 / -1' }}>
          <span className="eng-label">Supports (node x, node y or node xy)</span>
          <textarea rows={2} value={form.vals.supports} onChange={(e) => form.set('supports', e.target.value)} />
        </label>
        <label className="eng-field eng-wide" style={{ gridColumn: '1 / -1' }}>
          <span className="eng-label">Loads (node Fx Fy, N)</span>
          <textarea rows={2} value={form.vals.loads} onChange={(e) => form.set('loads', e.target.value)} />
        </label>
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Deflection() {
  const form = useForm('str.castigliano', { mode: 'cantilever', E: '200', I: '8.33e-6', L: '4', P: '10000', w: '2000' })
  const { mode } = form.vals
  const E = form.n('E')
  const I = form.n('I')
  const L = form.n('L')
  const P = form.n('P')
  const w = form.n('w')
  const valid = E > 0 && I > 0 && L > 0 && ok(P) && (mode === 'simply' || ok(w))
  let rows = []
  if (valid) {
    const args = { E: E * 1e9, I, L, P }
    const d = mode === 'cantilever' ? castiglianoCantilever({ ...args, w }) : castiglianoSimply(args)
    rows = [
      ['Deflection, Simpson (2000 intervals)', fmt(d.numeric), 'm'],
      ['Deflection, closed form', fmt(d.closed), 'm'],
    ]
  }

  return (
    <Calc
      title="Deflection by Castigliano's theorem"
      note="δ = ∫ M m dx / (EI) with uniform EI. Cantilever: M = P(L − x) + w(L − x)²/2, closed form PL³/(3EI) + wL⁴/(8EI). Simply supported, centre load: closed form PL³/(48EI). E in GPa, I in m⁴, L in m, loads in N and N/m."
    >
      <div className="eng-inputs">
        <Choice
          label="Case"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['cantilever', 'Cantilever, tip load P and uniform w'],
            ['simply', 'Simply supported, centre load P'],
          ]}
        />
        <Num form={form} name="E" label="Young's modulus E (GPa)" />
        <Num form={form} name="I" label="Second moment I (m⁴)" />
        <Num form={form} name="L" label="Length L (m)" />
        <Num form={form} name="P" label="Load P (N)" />
        {mode === 'cantilever' && <Num form={form} name="w" label="Uniform load w (N/m)" />}
      </div>
      <Results rows={rows} message={valid ? '' : 'Enter positive E, I and L, and numeric loads.'} />
    </Calc>
  )
}
