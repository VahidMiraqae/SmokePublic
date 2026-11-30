import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import {
  turning,
  solidification,
  RISER_RATIO,
  heatInput,
  sheetBend,
  capability,
  positionHole,
  positionShaft,
} from '../calc/manufacturing.js'

export default function Manufacturing() {
  return (
    <>
      <Turning />
      <Casting />
      <Welding />
      <Bending />
      <Capability />
      <Position />
    </>
  )
}

// Manufacturing uses the units each process is quoted in: mm, min, cm, kJ/mm and m/min.

const FEATURES = [
  ['hole', 'Hole (internal feature)'],
  ['shaft', 'Shaft (external feature)'],
]

function Turning() {
  const form = useForm('mfg.turning', { D: '100', N: '318', f: '0.2', ap: '2', kc: '2000', C: '300', n: '0.25' })
  const D = form.n('D')
  const N = form.n('N')
  const f = form.n('f')
  const ap = form.n('ap')
  const kc = form.n('kc')
  const C = form.n('C')
  const n = form.n('n')
  const valid = ok(D, N, f, ap, kc, C, n) && D > 0 && N > 0 && f > 0 && ap > 0 && kc > 0 && C > 0 && n > 0
  const r = valid ? turning({ D, N, f, ap, kc, C, n }) : null

  return (
    <Calc
      title="Turning: speed, removal rate, power and tool life"
      note="v = π D N / 1000 (m/min). Power P = k_c f a_p v / 60000 (kW). Taylor: v T^n = C, so T = (C / v)^(1/n)."
    >
      <div className="eng-inputs">
        <Num form={form} name="D" label="Workpiece diameter D (mm)" />
        <Num form={form} name="N" label="Spindle speed N (rpm)" />
        <Num form={form} name="f" label="Feed f (mm/rev)" />
        <Num form={form} name="ap" label="Depth of cut a_p (mm)" />
        <Num form={form} name="kc" label="Specific cutting force k_c (N/mm²)" />
        <Num form={form} name="C" label="Taylor C (m/min at T = 1 min)" />
        <Num form={form} name="n" label="Taylor exponent n" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Cutting speed v', fmt(r.v), 'm/min'],
            ['Feed rate', fmt(r.feed), 'mm/min'],
            ['Material removal rate', fmt(r.mrr), 'mm³/min'],
            ['Cutting power', fmt(r.power), 'kW'],
            ['Tool life T', fmt(r.toolLife), 'min'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive values for every input." />
      )}
    </Calc>
  )
}

function Casting() {
  const form = useForm('mfg.casting', { V: '1000', A: '600', B: '2', Vr: '2000', Ar: '900' })
  const V = form.n('V')
  const A = form.n('A')
  const B = form.n('B')
  const Vr = form.n('Vr')
  const Ar = form.n('Ar')
  const valid = ok(V, A, B, Vr, Ar) && V > 0 && A > 0 && B > 0 && Vr > 0 && Ar > 0
  const r = valid ? solidification({ V, A, B, Vr, Ar }) : null

  return (
    <Calc
      title="Casting solidification and riser (Chvorinov)"
      note="Modulus M = V / A (cm). Solidification time t = B M² (min). The riser modulus must be at least 1.2 times the casting modulus."
    >
      <div className="eng-inputs">
        <Num form={form} name="V" label="Casting volume V (cm³)" />
        <Num form={form} name="A" label="Casting cooling surface A (cm²)" />
        <Num form={form} name="B" label="Mould constant B (min/cm²)" />
        <Num form={form} name="Vr" label="Riser volume Vr (cm³)" />
        <Num form={form} name="Ar" label="Riser cooling surface Ar (cm²)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Casting modulus M', fmt(r.M), 'cm'],
            ['Solidification time t', fmt(r.t), 'min'],
            ['Riser modulus Mr', fmt(r.Mr), 'cm'],
            ['Riser modulus ÷ casting modulus', fmt(r.ratio), ''],
            [`Riser check (Mr ≥ ${RISER_RATIO} M)`, r.ratio >= RISER_RATIO ? 'Pass' : 'Fail', ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive volumes, areas and a mould constant." />
      )}
    </Calc>
  )
}

function Welding() {
  const form = useForm('mfg.weld', { V: '24', I: '200', v: '200', eta: '0.8' })
  const V = form.n('V')
  const I = form.n('I')
  const v = form.n('v')
  const eta = form.n('eta')
  const valid = ok(V, I, v, eta) && V > 0 && I > 0 && v > 0 && eta > 0 && eta <= 1
  const r = valid ? heatInput({ V, I, v, eta }) : null

  return (
    <Calc title="Welding heat input" note="H = η V I · 60 / (v × 1000) (kJ/mm), with the travel speed v in mm/min.">
      <div className="eng-inputs">
        <Num form={form} name="V" label="Arc voltage V (V)" />
        <Num form={form} name="I" label="Current I (A)" />
        <Num form={form} name="v" label="Travel speed v (mm/min)" />
        <Num form={form} name="eta" label="Arc efficiency η" />
      </div>
      {r ? (
        <Results rows={[['Heat input H', fmt(r.H), 'kJ/mm']]} />
      ) : (
        <Results rows={[]} message="Enter positive voltage, current and travel speed, and an efficiency above 0 up to 1." />
      )}
    </Calc>
  )
}

function Bending() {
  const form = useForm('mfg.bend', { t: '2', R: '2', theta: '90', K: '0.44', L1: '50', L2: '40' })
  const t = form.n('t')
  const R = form.n('R')
  const theta = form.n('theta')
  const K = form.n('K')
  const L1 = form.n('L1')
  const L2 = form.n('L2')
  const valid =
    ok(t, R, theta, K, L1, L2) && t > 0 && R >= 0 && theta > 0 && theta < 180 && K >= 0 && K <= 1 && L1 >= 0 && L2 >= 0
  const r = valid ? sheetBend({ t, R, thetaDeg: theta, K, L1, L2 }) : null

  return (
    <Calc
      title="Sheet-metal bending (K-factor)"
      note="BA = (π θ / 180)(R + K t). OSSB = tan(θ / 2)(R + t). BD = 2 OSSB − BA. Flat length = L1 + L2 − BD, with L1 and L2 the outside flange lengths."
    >
      <div className="eng-inputs">
        <Num form={form} name="t" label="Thickness t (mm)" />
        <Num form={form} name="R" label="Inside bend radius R (mm)" />
        <Num form={form} name="theta" label="Bend angle θ (deg)" />
        <Num form={form} name="K" label="K-factor (0 to 1)" />
        <Num form={form} name="L1" label="Outside flange L1 (mm)" />
        <Num form={form} name="L2" label="Outside flange L2 (mm)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Bend allowance BA', fmt(r.BA), 'mm'],
            ['Outside setback OSSB', fmt(r.OSSB), 'mm'],
            ['Bend deduction BD', fmt(r.BD), 'mm'],
            ['Flat length', fmt(r.flatLength), 'mm'],
          ]}
        />
      ) : (
        <Results
          rows={[]}
          message="Enter t > 0, R ≥ 0, a bend angle between 0 and 180 deg, K between 0 and 1, and non-negative flange lengths."
        />
      )}
    </Calc>
  )
}

function Capability() {
  const form = useForm('mfg.cap', { USL: '10.6', LSL: '9.4', mu: '10', sigma: '0.1' })
  const USL = form.n('USL')
  const LSL = form.n('LSL')
  const mu = form.n('mu')
  const sigma = form.n('sigma')
  const valid = ok(USL, LSL, mu, sigma) && USL > LSL && sigma > 0
  const r = valid ? capability({ USL, LSL, mu, sigma }) : null

  return (
    <Calc
      title="Process capability"
      note="Cp = (USL − LSL) / 6σ. Cpk = min(USL − μ, μ − LSL) / 3σ. Expected defects assume a normal process with mean μ and standard deviation σ."
    >
      <div className="eng-inputs">
        <Num form={form} name="USL" label="Upper spec limit USL" />
        <Num form={form} name="LSL" label="Lower spec limit LSL" />
        <Num form={form} name="mu" label="Process mean μ" />
        <Num form={form} name="sigma" label="Standard deviation σ" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Cp', fmt(r.Cp), ''],
            ['Cpk', fmt(r.Cpk), ''],
            ['Expected defects', fmt(r.ppm), 'ppm'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter USL above LSL, a mean, and a positive standard deviation." />
      )}
    </Calc>
  )
}

function Position() {
  const form = useForm('mfg.pos', { feature: 'hole', mmc: '10', lmc: '10.2', T: '0.1', actual: '10.1', dX: '0.03', dY: '0.04' })
  const { feature } = form.vals
  const mmc = form.n('mmc')
  const lmc = form.n('lmc')
  const T = form.n('T')
  const actual = form.n('actual')
  const dX = form.n('dX')
  const dY = form.n('dY')
  const valid = ok(mmc, lmc, T, actual, dX, dY) && T >= 0
  const p = valid ? (feature === 'hole' ? positionHole : positionShaft)({ mmc, lmc, T, actual, dX, dY }) : null

  return (
    <Calc
      title="GD&T position tolerance"
      note="Deviation = 2 √(dX² + dY²). Bonus = actual − MMC for a hole, MMC − actual for a shaft. Allowable = T + bonus. Pass when the deviation is at most the allowable."
    >
      <div className="eng-inputs">
        <Choice label="Feature" value={feature} onChange={(v) => form.set('feature', v)} options={FEATURES} />
        <Num form={form} name="mmc" label="MMC size (mm)" />
        <Num form={form} name="lmc" label="LMC size (mm)" />
        <Num form={form} name="T" label="Position tolerance T at MMC (mm)" />
        <Num form={form} name="actual" label="Actual size (mm)" />
        <Num form={form} name="dX" label="Measured deviation dX (mm)" />
        <Num form={form} name="dY" label="Measured deviation dY (mm)" />
      </div>
      {p ? (
        <>
          <Results
            rows={[
              ['Positional deviation', fmt(p.deviation), 'mm'],
              ['Bonus tolerance', fmt(p.bonus), 'mm'],
              ['Allowable position tolerance', fmt(p.allowable), 'mm'],
              ['Virtual condition', fmt(p.virtual), 'mm'],
              ['Result', p.margin >= 0 ? 'Pass' : 'Fail', ''],
            ]}
          />
          {p.outside ? <p className="text-error eng-msg">Actual size is outside the LMC–MMC range.</p> : null}
        </>
      ) : (
        <Results rows={[]} message="Enter all six values, with a position tolerance of zero or more." />
      )}
    </Calc>
  )
}
