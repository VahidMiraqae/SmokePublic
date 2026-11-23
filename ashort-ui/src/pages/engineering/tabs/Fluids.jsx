import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import { hydrostatic, reynolds, pipeFlow, venturiFlow, pumpPower, drag, terminalVelocity } from '../calc/fluids.js'
import { suddenExpansionK, minorLoss, parallelPipes, normalDepth, liftDrag, flatPlateBoundary } from '../calc/fluids2.js'
import { HydrostaticDiagram, ParallelPipesDiagram, VenturiDiagram } from '../diagrams.jsx'

export default function Fluids() {
  return (
    <>
      <Hydrostatic />
      <Reynolds />
      <PipeFlow />
      <Venturi />
      <Pump />
      <Drag />
      <Terminal />
      <MinorLoss />
      <ParallelPipes />
      <OpenChannel />
      <LiftDrag />
      <FlatPlate />
    </>
  )
}

function Hydrostatic() {
  const form = useForm('fluids.hydro', { rho: '998', h: '10', P0: '101325' })
  const rho = form.n('rho')
  const h = form.n('h')
  const P0 = form.n('P0')
  const valid = rho > 0 && ok(h, P0) && h >= 0
  const gauge = valid ? hydrostatic({ rho, h, P0: 0 }).P : NaN
  const absolute = valid ? hydrostatic({ rho, h, P0 }).P : NaN

  return (
    <Calc title="Hydrostatic pressure" note="Water is about 998 kg/m³ at 20 °C.">
      <div className="eng-inputs">
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
        <Num form={form} name="h" label="Depth h (m)" />
        <Num form={form} name="P0" label="Surface pressure P0 (Pa)" />
      </div>
      <Results
        rows={[
          ['Gauge pressure ρ g h', fmt(gauge), 'Pa'],
          ['Absolute pressure', fmt(absolute), 'Pa'],
        ]}
        message={valid ? '' : 'Enter a positive density and a depth of zero or more.'}
      />
      {valid && <HydrostaticDiagram h={h} gauge={gauge} />}
    </Calc>
  )
}

function Reynolds() {
  const form = useForm('fluids.re', { rho: '998', v: '1', D: '0.05', mu: '0.001002' })
  const rho = form.n('rho')
  const v = form.n('v')
  const D = form.n('D')
  const mu = form.n('mu')
  const valid = rho > 0 && ok(v) && D > 0 && mu > 0
  const r = valid ? reynolds({ rho, v, D, mu }) : null

  return (
    <Calc title="Reynolds number in a pipe" note="Laminar below 2300, turbulent above 4000.">
      <div className="eng-inputs">
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
        <Num form={form} name="v" label="Velocity v (m/s)" />
        <Num form={form} name="D" label="Pipe diameter D (m)" />
        <Num form={form} name="mu" label="Dynamic viscosity μ (Pa s)" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Reynolds number Re', fmt(r.Re), ''],
            ['Flow regime', r.regime[0].toUpperCase() + r.regime.slice(1), ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive density, diameter and viscosity." />
      )}
    </Calc>
  )
}

function PipeFlow() {
  const form = useForm('fluids.pipe', { Q: '0.005', D: '0.05', L: '100', rho: '998', mu: '0.001002', eps: '0.000045' })
  const Q = form.n('Q')
  const D = form.n('D')
  const L = form.n('L')
  const rho = form.n('rho')
  const mu = form.n('mu')
  const eps = form.n('eps')
  const valid = Q > 0 && D > 0 && L > 0 && rho > 0 && mu > 0 && ok(eps) && eps >= 0
  const p = valid ? pipeFlow({ Q, D, L, rho, mu, eps }) : null

  return (
    <Calc
      title="Pipe friction (Darcy–Weisbach)"
      note="Friction factor from 64/Re (laminar) or Swamee–Jain (turbulent). Between Re 2300 and 4000 the result is approximate. Roughness ε for commercial steel is about 0.000045 m."
    >
      <div className="eng-inputs">
        <Num form={form} name="Q" label="Flow rate Q (m³/s)" />
        <Num form={form} name="D" label="Pipe diameter D (m)" />
        <Num form={form} name="L" label="Pipe length L (m)" />
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
        <Num form={form} name="mu" label="Dynamic viscosity μ (Pa s)" />
        <Num form={form} name="eps" label="Roughness ε (m)" />
      </div>
      {p ? (
        <Results
          rows={[
            ['Mean velocity', fmt(p.v), 'm/s'],
            ['Reynolds number', fmt(p.Re), ''],
            ['Flow regime', p.regime[0].toUpperCase() + p.regime.slice(1), ''],
            ['Friction factor f', fmt(p.f), ''],
            ['Head loss hf', fmt(p.headLoss), 'm'],
            ['Pressure drop', fmt(p.pressureDrop), 'Pa'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive flow, diameter, length, density and viscosity." />
      )}
    </Calc>
  )
}

function Venturi() {
  const form = useForm('fluids.venturi', { dP: '20000', rho: '998', D1: '0.05', D2: '0.03', Cd: '0.98' })
  const dP = form.n('dP')
  const rho = form.n('rho')
  const D1 = form.n('D1')
  const D2 = form.n('D2')
  const Cd = form.n('Cd')
  const valid = dP >= 0 && rho > 0 && D1 > 0 && D2 > 0 && D2 < D1 && Cd > 0
  const r = valid ? venturiFlow({ dP, rho, D1, D2, Cd }) : null

  return (
    <Calc title="Flow through a venturi or orifice" note="Cd is about 0.98 for a venturi and about 0.6 for a sharp-edged orifice. The throat must be narrower than the pipe.">
      <div className="eng-inputs">
        <Num form={form} name="dP" label="Pressure difference ΔP (Pa)" />
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
        <Num form={form} name="D1" label="Pipe diameter D1 (m)" />
        <Num form={form} name="D2" label="Throat diameter D2 (m)" />
        <Num form={form} name="Cd" label="Discharge coefficient Cd" />
      </div>
      {r ? (
        <Results
          rows={[
            ['Flow rate Q', fmt(r.Q), 'm³/s'],
            ['Flow rate Q', fmt(r.Q * 1000), 'L/s'],
            ['Throat velocity', fmt(r.v2), 'm/s'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter a throat diameter smaller than the pipe diameter." />
      )}
      {r && <VenturiDiagram dP={dP} D1={D1} D2={D2} />}
    </Calc>
  )
}

function Pump() {
  const form = useForm('fluids.pump', { rho: '998', Q: '0.01', H: '30', eta: '0.7' })
  const rho = form.n('rho')
  const Q = form.n('Q')
  const H = form.n('H')
  const eta = form.n('eta')
  const valid = rho > 0 && Q >= 0 && H >= 0 && eta > 0 && eta <= 1
  const p = valid ? pumpPower({ rho, Q, H, eta }) : null

  return (
    <Calc title="Pump power" note="Efficiency is a fraction between 0 and 1.">
      <div className="eng-inputs">
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
        <Num form={form} name="Q" label="Flow rate Q (m³/s)" />
        <Num form={form} name="H" label="Head H (m)" />
        <Num form={form} name="eta" label="Pump efficiency η" />
      </div>
      {p ? (
        <Results
          rows={[
            ['Hydraulic power', fmt(p.hydraulic / 1000), 'kW'],
            ['Shaft power', fmt(p.shaft / 1000), 'kW'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter a density, flow and head, and an efficiency above 0 and up to 1." />
      )}
    </Calc>
  )
}

function Drag() {
  const form = useForm('fluids.drag', { rho: '1.204', v: '20', Cd: '0.47', A: '0.0314' })
  const rho = form.n('rho')
  const v = form.n('v')
  const Cd = form.n('Cd')
  const A = form.n('A')
  const valid = rho > 0 && ok(v, Cd, A) && v >= 0 && A >= 0
  const r = valid ? drag({ rho, v, Cd, A }) : null

  return (
    <Calc title="Drag force" note="Default: air at 20 °C, a 0.2 m diameter sphere (Cd about 0.47).">
      <div className="eng-inputs">
        <Num form={form} name="rho" label="Fluid density ρ (kg/m³)" />
        <Num form={form} name="v" label="Speed v (m/s)" />
        <Num form={form} name="Cd" label="Drag coefficient Cd" />
        <Num form={form} name="A" label="Frontal area A (m²)" />
      </div>
      <Results rows={r ? [['Drag force', fmt(r.F), 'N']] : []} message={valid ? '' : 'Enter a positive density and numeric values.'} />
    </Calc>
  )
}

function Terminal() {
  const form = useForm('fluids.terminal', { m: '0.5', rhoF: '1.204', Cd: '0.47', A: '0.0314', rhoB: '1000' })
  const m = form.n('m')
  const rhoF = form.n('rhoF')
  const Cd = form.n('Cd')
  const A = form.n('A')
  const rhoB = form.n('rhoB')
  const valid = m > 0 && rhoF > 0 && Cd > 0 && A > 0 && rhoB > 0
  const r = valid ? terminalVelocity({ m, rhoFluid: rhoF, Cd, A, rhoBody: rhoB }) : null
  const net = valid && rhoF > rhoB ? 'The body floats, so it has no terminal fall' : null

  return (
    <Calc title="Terminal velocity" note="A body falling through a fluid, balancing weight minus buoyancy against drag. Default: a 0.5 kg object of density 1000 kg/m³ falling in air.">
      <div className="eng-inputs">
        <Num form={form} name="m" label="Mass m (kg)" />
        <Num form={form} name="rhoB" label="Body density (kg/m³)" />
        <Num form={form} name="rhoF" label="Fluid density (kg/m³)" />
        <Num form={form} name="Cd" label="Drag coefficient Cd" />
        <Num form={form} name="A" label="Frontal area A (m²)" />
      </div>
      <Results
        rows={r && !net ? [['Terminal velocity', fmt(r.v), 'm/s']] : []}
        message={net || (valid ? '' : 'Enter positive values for every field.')}
      />
    </Calc>
  )
}

const FITTINGS = [
  ['sharp', 'Sharp-edged entrance (K 0.5)'],
  ['exit', 'Exit to tank (K 1.0)'],
  ['elbow90', '90° standard elbow (K 0.9)'],
  ['elbow45', '45° elbow (K 0.4)'],
  ['tee', 'Tee, flow through run (K 0.6)'],
  ['gate', 'Gate valve, open (K 0.2)'],
  ['globe', 'Globe valve, open (K 10)'],
  ['check', 'Swing check valve (K 2.5)'],
  ['custom', 'Custom K'],
  ['expansion', 'Sudden expansion (K from D1 and D2)'],
]
const FITTING_K = { sharp: 0.5, exit: 1.0, elbow90: 0.9, elbow45: 0.4, tee: 0.6, gate: 0.2, globe: 10, check: 2.5 }

function MinorLoss() {
  const form = useForm('flu2.minor', { Q: '0.01', D: '0.05', rho: '998', fitting: 'sharp', Kc: '1', D2: '0.1' })
  const Q = form.n('Q')
  const D = form.n('D')
  const rho = form.n('rho')
  const Kc = form.n('Kc')
  const D2 = form.n('D2')
  const fitting = form.vals.fitting
  const expansion = fitting === 'expansion'
  const K = fitting === 'custom' ? Kc : expansion ? suddenExpansionK({ D1: D, D2 }).K : FITTING_K[fitting]
  const valid = Q > 0 && D > 0 && rho > 0 && ok(K) && K >= 0
  const r = valid ? minorLoss({ Q, D, K, rho }) : null

  return (
    <Calc title="Minor losses in pipe fittings" note="Typical handbook K values; check your fitting data. Sudden expansion: K = (1 − A1/A2)² on the upstream velocity, so D is D1.">
      <div className="eng-inputs">
        <Num form={form} name="Q" label="Flow rate Q (m³/s)" />
        <Num form={form} name="D" label={expansion ? 'Upstream diameter D1 (m)' : 'Pipe diameter D (m)'} />
        <Choice label="Fitting" value={fitting} onChange={(v) => form.set('fitting', v)} options={FITTINGS} />
        {fitting === 'custom' && <Num form={form} name="Kc" label="Loss coefficient K" />}
        {expansion && <Num form={form} name="D2" label="Downstream diameter D2 (m)" />}
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
      </div>
      <Results
        rows={
          r
            ? [
                ['Mean velocity v', fmt(r.v), 'm/s'],
                ['Loss coefficient K', fmt(K), ''],
                ['Minor head loss hm', fmt(r.hm), 'm'],
                ['Pressure drop', fmt(r.dP), 'Pa'],
              ]
            : []
        }
        message={valid ? '' : 'Enter positive flow, diameter and density, and a valid K.'}
      />
    </Calc>
  )
}

function ParallelPipes() {
  const form = useForm('flu2.parallel', { Q: '0.01', L1: '100', D1: '0.05', L2: '150', D2: '0.04', eps: '0.000045', rho: '998', mu: '0.001002' })
  const Q = form.n('Q')
  const L1 = form.n('L1')
  const D1 = form.n('D1')
  const L2 = form.n('L2')
  const D2 = form.n('D2')
  const eps = form.n('eps')
  const rho = form.n('rho')
  const mu = form.n('mu')
  const valid = Q > 0 && L1 > 0 && D1 > 0 && L2 > 0 && D2 > 0 && ok(eps) && eps >= 0 && rho > 0 && mu > 0
  const r = valid ? parallelPipes({ Q, L1, L2, D1, D2, eps, rho, mu }) : null
  const solved = r && Math.abs(r.Q1 + r.Q2 - Q) <= 1e-6 * Q

  return (
    <Calc title="Two pipes in parallel" note="Both pipes share one head loss h. Solved by bisection between 1e-9 and 1e4 m.">
      <div className="eng-inputs">
        <Num form={form} name="Q" label="Total flow Q (m³/s)" />
        <Num form={form} name="L1" label="Length of pipe 1 L1 (m)" />
        <Num form={form} name="D1" label="Diameter of pipe 1 D1 (m)" />
        <Num form={form} name="L2" label="Length of pipe 2 L2 (m)" />
        <Num form={form} name="D2" label="Diameter of pipe 2 D2 (m)" />
        <Num form={form} name="eps" label="Roughness ε (m)" />
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
        <Num form={form} name="mu" label="Dynamic viscosity μ (Pa s)" />
      </div>
      <Results
        rows={
          solved
            ? [
                ['Head loss h', fmt(r.h), 'm'],
                ['Flow in pipe 1 Q1', fmt(r.Q1), 'm³/s'],
                ['Flow in pipe 2 Q2', fmt(r.Q2), 'm³/s'],
                ['Velocity in pipe 1 v1', fmt(r.v1), 'm/s'],
                ['Velocity in pipe 2 v2', fmt(r.v2), 'm/s'],
              ]
            : []
        }
        message={valid ? (solved ? '' : 'No solution in the head range 1e-9 to 1e4 m for this flow.') : 'Enter positive flows, lengths, diameters, density and viscosity.'}
      />
      {solved && <ParallelPipesDiagram Q={Q} D1={D1} D2={D2} r={r} />}
    </Calc>
  )
}

function OpenChannel() {
  const form = useForm('flu2.channel', { b: '3', S: '0.001', manning: '0.03', Q: '5' })
  const b = form.n('b')
  const S = form.n('S')
  const manning = form.n('manning')
  const Q = form.n('Q')
  const valid = b > 0 && S > 0 && manning > 0 && Q > 0
  const r = valid ? normalDepth({ b, S, n: manning, Q }) : null
  const regime = r ? (r.Fr < 1 ? 'Subcritical (Fr < 1)' : r.Fr > 1 ? 'Supercritical (Fr > 1)' : 'Critical (Fr = 1)') : ''

  return (
    <Calc title="Normal depth in a wide rectangular channel" note="Manning equation with bisection for the normal depth. Default: 3 m wide, slope 0.001, n 0.03, 5 m³/s.">
      <div className="eng-inputs">
        <Num form={form} name="b" label="Channel width b (m)" />
        <Num form={form} name="S" label="Bed slope S" />
        <Num form={form} name="manning" label="Manning n" />
        <Num form={form} name="Q" label="Flow rate Q (m³/s)" />
      </div>
      <Results
        rows={
          r
            ? [
                ['Normal depth y', fmt(r.y), 'm'],
                ['Mean velocity V', fmt(r.V), 'm/s'],
                ['Froude number Fr', fmt(r.Fr), ''],
                ['Flow regime', regime, ''],
                ['Critical depth yc', fmt(r.yc), 'm'],
              ]
            : []
        }
        message={valid ? '' : 'Enter positive width, slope, Manning n and flow.'}
      />
    </Calc>
  )
}

function LiftDrag() {
  const form = useForm('flu2.lift', { rho: '1.225', v: '50', A: '10', CL: '0.5', CD: '0.03' })
  const rho = form.n('rho')
  const v = form.n('v')
  const A = form.n('A')
  const CL = form.n('CL')
  const CD = form.n('CD')
  const valid = rho > 0 && ok(v, A, CL, CD) && v >= 0 && A > 0 && CD > 0
  const r = valid ? liftDrag({ rho, v, A, CL, CD }) : null

  return (
    <Calc title="Lift and drag on a body" note="Lift and drag from coefficients based on the reference area A. Default: air at 1.225 kg/m³, 50 m/s, A 10 m².">
      <div className="eng-inputs">
        <Num form={form} name="rho" label="Fluid density ρ (kg/m³)" />
        <Num form={form} name="v" label="Speed v (m/s)" />
        <Num form={form} name="A" label="Reference area A (m²)" />
        <Num form={form} name="CL" label="Lift coefficient C_L" />
        <Num form={form} name="CD" label="Drag coefficient C_D" />
      </div>
      <Results
        rows={r ? [['Lift F_L', fmt(r.FL), 'N'], ['Drag F_D', fmt(r.FD), 'N'], ['Lift-to-drag ratio L/D', fmt(r.LD), '']] : []}
        message={valid ? '' : 'Enter a positive density and area, a speed of zero or more, and a positive C_D.'}
      />
    </Calc>
  )
}

function FlatPlate() {
  const form = useForm('flu2.plate', { U: '10', rho: '1000', mu: '0.001', x: '1', L: '1' })
  const U = form.n('U')
  const rho = form.n('rho')
  const mu = form.n('mu')
  const x = form.n('x')
  const L = form.n('L')
  const valid = U > 0 && rho > 0 && mu > 0 && x > 0 && L > 0
  const r = valid ? flatPlateBoundary({ U, rho, mu, x, L }) : null

  return (
    <Calc title="Flat-plate boundary layer" note="Laminar below Re 5 × 10⁵, turbulent above. Drag is for one side of the plate, per metre of width.">
      <div className="eng-inputs">
        <Num form={form} name="U" label="Free-stream speed U (m/s)" />
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
        <Num form={form} name="mu" label="Dynamic viscosity μ (Pa s)" />
        <Num form={form} name="x" label="Distance from leading edge x (m)" />
        <Num form={form} name="L" label="Plate length L (m)" />
      </div>
      <Results
        rows={
          r
            ? [
                ['Reynolds number at x', fmt(r.Rex), ''],
                ['Flow regime at x', r.regime[0].toUpperCase() + r.regime.slice(1), ''],
                ['Boundary layer thickness δ at x', fmt(r.delta), 'm'],
                ['Local friction coefficient Cf,x', fmt(r.CfX), ''],
                ['Average friction coefficient over L', fmt(r.CfAvg), ''],
                ['Drag per unit width (one side)', fmt(r.drag), 'N/m'],
              ]
            : []
        }
        message={valid ? '' : 'Enter positive speed, density, viscosity, x and L.'}
      />
    </Calc>
  )
}
