import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import { PlaneWallDiagram, CylinderWallDiagram, ExchangerDiagram } from '../diagrams.jsx'
import {
  planeWall,
  cylinderWall,
  convection,
  overallPlaneWall,
  radiation,
  lumpedCapacitance,
  finEfficiency,
  dittusBoelter,
  lmtd,
} from '../calc/heat.js'
import {
  naturalVerticalPlate,
  naturalHorizontalCylinder,
  forcedExternal,
  filmCondensation,
  poolBoilingRohsenow,
  effectivenessNTU,
  semiInfiniteSolid,
  coaxialDisks,
} from '../calc/heat2.js'

export default function Heat() {
  return (
    <>
      <PlaneWall />
      <CylinderWall />
      <Convection />
      <Overall />
      <Radiation />
      <Lumped />
      <Fin />
      <TubeFlow />
      <Exchanger />
      <VerticalPlate />
      <HorizontalCylinder />
      <ForcedExternal />
      <Condensation />
      <PoolBoiling />
      <Effectiveness />
      <SemiInfinite />
      <ViewFactor />
    </>
  )
}

function PlaneWall() {
  const form = useForm('heat.plane', { k: '0.04', A: '1', L: '0.1', T1: '40', T2: '20' })
  const k = form.n('k')
  const A = form.n('A')
  const L = form.n('L')
  const T1 = form.n('T1')
  const T2 = form.n('T2')
  const valid = k > 0 && A > 0 && L > 0 && ok(T1, T2)
  const r = valid ? planeWall({ k, A, L, T1, T2 }) : null

  return (
    <Calc title="Conduction through a plane wall" note="Temperatures may be in °C or K, since only the difference matters. Default: 100 mm of insulation.">
      <div className="eng-inputs">
        <Num form={form} name="k" label="Conductivity k (W/(m K))" />
        <Num form={form} name="A" label="Area A (m²)" />
        <Num form={form} name="L" label="Thickness L (m)" />
        <Num form={form} name="T1" label="Hot face T1" />
        <Num form={form} name="T2" label="Cold face T2" />
      </div>
      <Results
        rows={r ? [['Heat flow q', fmt(r.q), 'W'], ['Thermal resistance R', fmt(r.R), 'K/W']] : []}
        message={valid ? '' : 'Enter positive k, A and L, and both temperatures.'}
      />
      {r && <PlaneWallDiagram L={L} T1={T1} T2={T2} q={r.q} />}
    </Calc>
  )
}

function CylinderWall() {
  const form = useForm('heat.cyl', { k: '0.04', L: '1', r1: '0.02', r2: '0.04', T1: '60', T2: '20' })
  const k = form.n('k')
  const L = form.n('L')
  const r1 = form.n('r1')
  const r2 = form.n('r2')
  const T1 = form.n('T1')
  const T2 = form.n('T2')
  const valid = k > 0 && L > 0 && r1 > 0 && r2 > r1 && ok(T1, T2)
  const r = valid ? cylinderWall({ k, L, r1, r2, T1, T2 }) : null

  return (
    <Calc title="Conduction through a pipe wall" note="Radial conduction through a hollow cylinder of length L.">
      <div className="eng-inputs">
        <Num form={form} name="k" label="Conductivity k (W/(m K))" />
        <Num form={form} name="L" label="Length L (m)" />
        <Num form={form} name="r1" label="Inner radius r1 (m)" />
        <Num form={form} name="r2" label="Outer radius r2 (m)" />
        <Num form={form} name="T1" label="Inner surface T1" />
        <Num form={form} name="T2" label="Outer surface T2" />
      </div>
      <Results
        rows={r ? [['Heat flow q', fmt(r.q), 'W'], ['Thermal resistance R', fmt(r.R), 'K/W']] : []}
        message={valid ? '' : 'Enter positive values, with the outer radius larger than the inner.'}
      />
      {r && <CylinderWallDiagram r1={r1} r2={r2} T1={T1} T2={T2} q={r.q} />}
    </Calc>
  )
}

function Convection() {
  const form = useForm('heat.conv', { h: '25', A: '2', Ts: '80', Tinf: '20' })
  const h = form.n('h')
  const A = form.n('A')
  const Ts = form.n('Ts')
  const Tinf = form.n('Tinf')
  const valid = h > 0 && A > 0 && ok(Ts, Tinf)
  const r = valid ? convection({ h, A, Ts, Tinf }) : null

  return (
    <Calc title="Convection" note="Newton's law of cooling. h is about 5–25 W/(m² K) for natural air convection and 50–10000 for forced flows.">
      <div className="eng-inputs">
        <Num form={form} name="h" label="Heat transfer coefficient h (W/(m² K))" />
        <Num form={form} name="A" label="Surface area A (m²)" />
        <Num form={form} name="Ts" label="Surface temperature Ts" />
        <Num form={form} name="Tinf" label="Fluid temperature T∞" />
      </div>
      <Results
        rows={r ? [['Heat flow q', fmt(r.q), 'W'], ['Thermal resistance R', fmt(r.R), 'K/W']] : []}
        message={valid ? '' : 'Enter a positive h and area, and both temperatures.'}
      />
    </Calc>
  )
}

function Overall() {
  const form = useForm('heat.overall', { h1: '1000', h2: '25', k: '0.04', L: '0.1', A: '1', T1: '60', T2: '20' })
  const h1 = form.n('h1')
  const h2 = form.n('h2')
  const k = form.n('k')
  const L = form.n('L')
  const A = form.n('A')
  const T1 = form.n('T1')
  const T2 = form.n('T2')
  const valid = h1 > 0 && h2 > 0 && k > 0 && L > 0 && A > 0 && ok(T1, T2)
  const r = valid ? overallPlaneWall({ h1, h2, k, L, A, T1, T2 }) : null

  return (
    <Calc
      title="Wall between two fluids"
      note="Convection on both sides with conduction through the wall. T1 is the fluid on side 1, T2 on side 2. U is based on the area A."
    >
      <div className="eng-inputs">
        <Num form={form} name="h1" label="Coefficient side 1 h1 (W/(m² K))" />
        <Num form={form} name="h2" label="Coefficient side 2 h2 (W/(m² K))" />
        <Num form={form} name="k" label="Wall conductivity k (W/(m K))" />
        <Num form={form} name="L" label="Wall thickness L (m)" />
        <Num form={form} name="A" label="Area A (m²)" />
        <Num form={form} name="T1" label="Fluid 1 temperature" />
        <Num form={form} name="T2" label="Fluid 2 temperature" />
      </div>
      <Results
        rows={r ? [['Heat flow q', fmt(r.q), 'W'], ['Overall coefficient U', fmt(r.U), 'W/(m² K)']] : []}
        message={valid ? '' : 'Enter positive coefficients, conductivity, thickness and area.'}
      />
    </Calc>
  )
}

function Radiation() {
  const form = useForm('heat.rad', { eps: '0.9', A: '1', Ts: '400', Tsur: '293' })
  const eps = form.n('eps')
  const A = form.n('A')
  const Ts = form.n('Ts')
  const Tsur = form.n('Tsur')
  const valid = eps >= 0 && eps <= 1 && A > 0 && Ts > 0 && Tsur > 0
  const r = valid ? radiation({ eps, A, Ts, Tsur }) : null

  return (
    <Calc title="Radiation exchange" note="Temperatures must be in K. Emissivity ε is between 0 and 1.">
      <div className="eng-inputs">
        <Num form={form} name="eps" label="Emissivity ε" />
        <Num form={form} name="A" label="Surface area A (m²)" />
        <Num form={form} name="Ts" label="Surface temperature Ts (K)" />
        <Num form={form} name="Tsur" label="Surroundings Tsur (K)" />
      </div>
      <Results
        rows={r ? [['Net radiated heat', fmt(r.q), 'W']] : []}
        message={valid ? '' : 'Enter ε between 0 and 1, a positive area, and temperatures in K.'}
      />
    </Calc>
  )
}

function Lumped() {
  const form = useForm('heat.lumped', {
    rho: '7800',
    c: '500',
    V: '0.0000042',
    A: '0.0012566',
    h: '50',
    k: '40',
    Ti: '300',
    Tinf: '25',
    t: '60',
  })
  const rho = form.n('rho')
  const c = form.n('c')
  const V = form.n('V')
  const A = form.n('A')
  const h = form.n('h')
  const k = form.n('k')
  const Ti = form.n('Ti')
  const Tinf = form.n('Tinf')
  const t = form.n('t')
  const valid = rho > 0 && c > 0 && V > 0 && A > 0 && h > 0 && k > 0 && ok(Ti, Tinf) && t >= 0
  const r = valid ? lumpedCapacitance({ rho, c, V, A, h, k, Ti, Tinf, t }) : null

  return (
    <Calc
      title="Cooling of a small body (lumped capacitance)"
      note="Valid when the Biot number is below 0.1, i.e. the body has almost uniform temperature. Default: a 20 mm steel ball at 300 with a 25 ambient (any consistent unit)."
    >
      <div className="eng-inputs">
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
        <Num form={form} name="c" label="Specific heat c (J/(kg K))" />
        <Num form={form} name="V" label="Volume V (m³)" />
        <Num form={form} name="A" label="Surface area A (m²)" />
        <Num form={form} name="h" label="Coefficient h (W/(m² K))" />
        <Num form={form} name="k" label="Conductivity k (W/(m K))" />
        <Num form={form} name="Ti" label="Initial temperature Ti" />
        <Num form={form} name="Tinf" label="Ambient temperature T∞" />
        <Num form={form} name="t" label="Time t (s)" />
      </div>
      <Results
        rows={
          r
            ? [
                ['Temperature at time t', fmt(r.T), 'same unit as Ti'],
                ['Time constant τ', fmt(r.tau), 's'],
                ['Biot number Bi', fmt(r.Bi), ''],
                ['Lumped model valid?', r.valid ? 'Yes' : 'No, Bi is 0.1 or more', ''],
              ]
            : []
        }
        message={valid ? '' : 'Enter positive properties and geometry, and a time of zero or more.'}
      />
    </Calc>
  )
}

const FIN_GEOMETRIES = [
  ['pin', 'Pin (round) fin'],
  ['plate', 'Thin plate fin'],
]

function Fin() {
  const form = useForm('heat.fin', { geometry: 'pin', h: '50', k: '200', L: '0.02', D: '0.004', t: '0.001' })
  const geometry = form.vals.geometry
  const h = form.n('h')
  const k = form.n('k')
  const L = form.n('L')
  const D = form.n('D')
  const t = form.n('t')
  const sizeOk = geometry === 'pin' ? D > 0 : t > 0
  const valid = h > 0 && k > 0 && L > 0 && sizeOk
  const r = valid ? finEfficiency({ h, k, L, geometry, D, t }) : null

  return (
    <Calc title="Fin efficiency" note="Insulated tip. Efficiency is the heat actually given off compared with a fin at base temperature everywhere.">
      <div className="eng-inputs">
        <Choice label="Fin type" value={geometry} onChange={(v) => form.set('geometry', v)} options={FIN_GEOMETRIES} />
        <Num form={form} name="h" label="Coefficient h (W/(m² K))" />
        <Num form={form} name="k" label="Fin conductivity k (W/(m K))" />
        <Num form={form} name="L" label="Fin length L (m)" />
        {geometry === 'pin' ? (
          <Num form={form} name="D" label="Pin diameter D (m)" />
        ) : (
          <Num form={form} name="t" label="Plate thickness t (m)" />
        )}
      </div>
      <Results
        rows={r ? [['Fin efficiency η', fmt(r.efficiency * 100), '%'], ['Parameter mL', fmt(r.mL), '']] : []}
        message={valid ? '' : 'Enter positive values for every field.'}
      />
    </Calc>
  )
}

function TubeFlow() {
  const form = useForm('heat.tube', { Re: '50000', Pr: '7', k: '0.6', D: '0.02', heating: 'yes' })
  const Re = form.n('Re')
  const Pr = form.n('Pr')
  const k = form.n('k')
  const D = form.n('D')
  const valid = Re > 0 && Pr > 0 && k > 0 && D > 0
  const r = valid ? dittusBoelter({ Re, Pr, k, D, heating: form.vals.heating === 'yes' }) : null

  return (
    <Calc
      title="Turbulent flow inside a tube (Dittus–Boelter)"
      note="Valid for Re of at least 10 000, 0.6 ≤ Pr ≤ 160 and length over diameter of at least 10. Get Re from the Reynolds tool on the Fluids tab."
    >
      <div className="eng-inputs">
        <Num form={form} name="Re" label="Reynolds number Re" />
        <Num form={form} name="Pr" label="Prandtl number Pr" />
        <Num form={form} name="k" label="Fluid conductivity k (W/(m K))" />
        <Num form={form} name="D" label="Tube diameter D (m)" />
        <Choice
          label="Fluid is"
          value={form.vals.heating}
          onChange={(v) => form.set('heating', v)}
          options={[
            ['yes', 'Being heated'],
            ['no', 'Being cooled'],
          ]}
        />
      </div>
      <Results
        rows={r ? [['Nusselt number Nu', fmt(r.Nu), ''], ['Heat transfer coefficient h', fmt(r.h), 'W/(m² K)']] : []}
        message={valid ? '' : 'Enter positive Re, Pr, k and D.'}
      />
    </Calc>
  )
}

function Exchanger() {
  const form = useForm('heat.hx', { U: '500', A: '10', dT1: '60', dT2: '20' })
  const U = form.n('U')
  const A = form.n('A')
  const dT1 = form.n('dT1')
  const dT2 = form.n('dT2')
  const valid = U > 0 && A > 0 && dT1 > 0 && dT2 > 0
  const lm = valid ? lmtd({ dT1, dT2 }).dTlm : NaN
  const Q = valid ? U * A * lm : NaN

  return (
    <Calc
      title="Heat exchanger (log-mean temperature difference)"
      note="dT1 and dT2 are the temperature differences between the two fluids at the two ends of the exchanger. Both must be positive."
    >
      <div className="eng-inputs">
        <Num form={form} name="U" label="Overall coefficient U (W/(m² K))" />
        <Num form={form} name="A" label="Heat transfer area A (m²)" />
        <Num form={form} name="dT1" label="Temperature difference at end 1 (K)" />
        <Num form={form} name="dT2" label="Temperature difference at end 2 (K)" />
      </div>
      <Results
        rows={valid ? [['Log-mean temperature difference', fmt(lm), 'K'], ['Heat transfer rate Q', fmt(Q), 'W']] : []}
        message={valid ? '' : 'Enter positive U, area, and both end temperature differences.'}
      />
    </Calc>
  )
}

function VerticalPlate() {
  const form = useForm('heat2.vplate', { Ts: '60', Tinf: '25', L: '0.3', k: '0.026', nu: '1.6e-5', alpha: '2.2e-5', Pr: '0.71' })
  const Ts = form.n('Ts')
  const Tinf = form.n('Tinf')
  const L = form.n('L')
  const k = form.n('k')
  const nu = form.n('nu')
  const alpha = form.n('alpha')
  const Pr = form.n('Pr')
  const valid = ok(Ts, Tinf, L, k, nu, alpha, Pr) && Ts > Tinf && L > 0 && k > 0 && nu > 0 && alpha > 0 && Pr > 0
  const r = valid ? naturalVerticalPlate({ Ts, Tinf, L, k, nu, alpha, Pr }) : null

  return (
    <Calc title="Natural convection, vertical plate" note="Churchill–Chu correlation for an isothermal plate. Defaults: air at 25 °C. The surface must be hotter than the fluid.">
      <div className="eng-inputs">
        <Num form={form} name="Ts" label="Surface temperature Ts (°C)" />
        <Num form={form} name="Tinf" label="Fluid temperature T∞ (°C)" />
        <Num form={form} name="L" label="Plate height L (m)" />
        <Num form={form} name="k" label="Fluid conductivity k (W/(m K))" />
        <Num form={form} name="nu" label="Kinematic viscosity ν (m²/s)" />
        <Num form={form} name="alpha" label="Thermal diffusivity α (m²/s)" />
        <Num form={form} name="Pr" label="Prandtl number Pr" />
      </div>
      <Results
        rows={
          r
            ? [
                ['Rayleigh number Ra', fmt(r.Ra), ''],
                ['Nusselt number Nu', fmt(r.Nu), ''],
                ['Heat transfer coefficient h', fmt(r.h), 'W/(m² K)'],
              ]
            : []
        }
        message={valid ? '' : 'Enter positive L, k, ν, α and Pr, and a surface temperature above the fluid.'}
      />
    </Calc>
  )
}

function HorizontalCylinder() {
  const form = useForm('heat2.hcyl', { Ts: '60', Tinf: '25', D: '0.05', k: '0.026', nu: '1.6e-5', alpha: '2.2e-5', Pr: '0.71' })
  const Ts = form.n('Ts')
  const Tinf = form.n('Tinf')
  const D = form.n('D')
  const k = form.n('k')
  const nu = form.n('nu')
  const alpha = form.n('alpha')
  const Pr = form.n('Pr')
  const valid = ok(Ts, Tinf, D, k, nu, alpha, Pr) && Ts > Tinf && D > 0 && k > 0 && nu > 0 && alpha > 0 && Pr > 0
  const r = valid ? naturalHorizontalCylinder({ Ts, Tinf, D, k, nu, alpha, Pr }) : null

  return (
    <Calc title="Natural convection, horizontal cylinder" note="Churchill–Chu correlation for an isothermal cylinder. Defaults: air at 25 °C. The surface must be hotter than the fluid.">
      <div className="eng-inputs">
        <Num form={form} name="Ts" label="Surface temperature Ts (°C)" />
        <Num form={form} name="Tinf" label="Fluid temperature T∞ (°C)" />
        <Num form={form} name="D" label="Cylinder diameter D (m)" />
        <Num form={form} name="k" label="Fluid conductivity k (W/(m K))" />
        <Num form={form} name="nu" label="Kinematic viscosity ν (m²/s)" />
        <Num form={form} name="alpha" label="Thermal diffusivity α (m²/s)" />
        <Num form={form} name="Pr" label="Prandtl number Pr" />
      </div>
      <Results
        rows={
          r
            ? [
                ['Rayleigh number Ra', fmt(r.Ra), ''],
                ['Nusselt number Nu', fmt(r.Nu), ''],
                ['Heat transfer coefficient h', fmt(r.h), 'W/(m² K)'],
              ]
            : []
        }
        message={valid ? '' : 'Enter positive D, k, ν, α and Pr, and a surface temperature above the fluid.'}
      />
    </Calc>
  )
}

const FLOW_GEOMETRIES = [
  ['plate', 'Flat plate, average over length L'],
  ['cylinder', 'Circular cylinder in crossflow'],
]

function ForcedExternal() {
  const form = useForm('heat2.forced', { geometry: 'plate', U: '10', L: '0.5', rho: '1.184', mu: '1.85e-5', k: '0.0263', Pr: '0.707' })
  const geometry = form.vals.geometry
  const U = form.n('U')
  const L = form.n('L')
  const rho = form.n('rho')
  const mu = form.n('mu')
  const k = form.n('k')
  const Pr = form.n('Pr')
  const valid = ok(U, L, rho, mu, k, Pr) && U > 0 && L > 0 && rho > 0 && mu > 0 && k > 0 && Pr > 0
  const r = valid ? forcedExternal({ geometry, U, L, rho, mu, k, Pr }) : null
  const tooHigh = r !== null && geometry === 'plate' && r.Re > 1e7

  return (
    <Calc
      title="Forced convection, external flow"
      note="Plate: laminar below Re 5 × 10⁵, mixed up to Re 10⁷. Cylinder: Churchill–Bernstein for all Re. Defaults: air at 25 °C, 10 m/s over a 0.5 m plate."
    >
      <div className="eng-inputs">
        <Choice label="Shape" value={geometry} onChange={(v) => form.set('geometry', v)} options={FLOW_GEOMETRIES} />
        <Num form={form} name="U" label="Free-stream speed U (m/s)" />
        <Num form={form} name="L" label={geometry === 'plate' ? 'Plate length L (m)' : 'Cylinder diameter D (m)'} />
        <Num form={form} name="rho" label="Fluid density ρ (kg/m³)" />
        <Num form={form} name="mu" label="Dynamic viscosity μ (Pa s)" />
        <Num form={form} name="k" label="Fluid conductivity k (W/(m K))" />
        <Num form={form} name="Pr" label="Prandtl number Pr" />
      </div>
      <Results
        rows={
          r && !tooHigh
            ? [
                ['Reynolds number Re', fmt(r.Re), ''],
                ['Nusselt number Nu', fmt(r.Nu), ''],
                ['Heat transfer coefficient h', fmt(r.h), 'W/(m² K)'],
              ]
            : []
        }
        message={valid ? (tooHigh ? 'The flat-plate correlation covers Re up to 10⁷.' : '') : 'Enter positive values for every field.'}
      />
    </Calc>
  )
}

function Condensation() {
  const form = useForm('heat2.cond', { rhoL: '958', rhoV: '0.6', muL: '0.00028', kL: '0.68', hfg: '2257000', cpL: '4216', L: '0.1', dT: '10' })
  const rhoL = form.n('rhoL')
  const rhoV = form.n('rhoV')
  const muL = form.n('muL')
  const kL = form.n('kL')
  const hfg = form.n('hfg')
  const cpL = form.n('cpL')
  const L = form.n('L')
  const dT = form.n('dT')
  const valid = ok(rhoL, rhoV, muL, kL, hfg, cpL, L, dT) && rhoL > rhoV && rhoV >= 0 && muL > 0 && kL > 0 && hfg > 0 && cpL > 0 && L > 0 && dT > 0
  const r = valid ? filmCondensation({ rhoL, rhoV, muL, kL, hfg, cpL, L, dT }) : null

  return (
    <Calc title="Film condensation on a vertical plate" note="Nusselt laminar film. Defaults: water condensing at 1 atm on a plate 0.1 m high, with dT = Tsat − Ts = 10 K.">
      <div className="eng-inputs">
        <Num form={form} name="rhoL" label="Liquid density ρl (kg/m³)" />
        <Num form={form} name="rhoV" label="Vapour density ρv (kg/m³)" />
        <Num form={form} name="muL" label="Liquid viscosity μl (Pa s)" />
        <Num form={form} name="kL" label="Liquid conductivity kl (W/(m K))" />
        <Num form={form} name="hfg" label="Latent heat h_fg (J/kg)" />
        <Num form={form} name="cpL" label="Liquid specific heat cpl (J/(kg K))" />
        <Num form={form} name="L" label="Plate height L (m)" />
        <Num form={form} name="dT" label="Subcooling dT = Tsat − Ts (K)" />
      </div>
      <Results
        rows={
          r
            ? [
                ['Corrected latent heat h′fg', fmt(r.hfgPrime), 'J/kg'],
                ['Condensation coefficient h', fmt(r.h), 'W/(m² K)'],
              ]
            : []
        }
        message={valid ? '' : 'Enter positive properties, height and temperature difference, with vapour density below liquid density.'}
      />
    </Calc>
  )
}

const FLUID_CLASSES = [
  ['water', 'Water (n = 1.0)'],
  ['other', 'Other fluid (n = 1.7)'],
]

function PoolBoiling() {
  const form = useForm('heat2.boil', {
    fluid: 'water',
    muL: '0.00028',
    hfg: '2257000',
    rhoL: '958',
    rhoV: '0.6',
    sigma: '0.0589',
    cpL: '4216',
    PrL: '1.75',
    dTe: '10',
    Csf: '0.013',
  })
  const fluid = form.vals.fluid
  const muL = form.n('muL')
  const hfg = form.n('hfg')
  const rhoL = form.n('rhoL')
  const rhoV = form.n('rhoV')
  const sigma = form.n('sigma')
  const cpL = form.n('cpL')
  const PrL = form.n('PrL')
  const dTe = form.n('dTe')
  const Csf = form.n('Csf')
  const n = fluid === 'water' ? 1.0 : 1.7
  const valid = ok(muL, hfg, rhoL, rhoV, sigma, cpL, PrL, dTe, Csf) && muL > 0 && hfg > 0 && rhoL > rhoV && rhoV >= 0 && sigma > 0 && cpL > 0 && PrL > 0 && dTe > 0 && Csf > 0
  const r = valid ? poolBoilingRohsenow({ muL, hfg, rhoL, rhoV, sigma, cpL, PrL, dTe, Csf, n }) : null

  return (
    <Calc title="Nucleate pool boiling (Rohsenow)" note="Heat flux from the Rohsenow correlation. Defaults: water at 1 atm, excess temperature dTe = Ts − Tsat = 10 K, Csf 0.013 (water on polished copper).">
      <div className="eng-inputs">
        <Choice label="Fluid" value={fluid} onChange={(v) => form.set('fluid', v)} options={FLUID_CLASSES} />
        <Num form={form} name="muL" label="Liquid viscosity μl (Pa s)" />
        <Num form={form} name="hfg" label="Latent heat h_fg (J/kg)" />
        <Num form={form} name="rhoL" label="Liquid density ρl (kg/m³)" />
        <Num form={form} name="rhoV" label="Vapour density ρv (kg/m³)" />
        <Num form={form} name="sigma" label="Surface tension σ (N/m)" />
        <Num form={form} name="cpL" label="Liquid specific heat cpl (J/(kg K))" />
        <Num form={form} name="PrL" label="Liquid Prandtl number Prl" />
        <Num form={form} name="dTe" label="Excess temperature dTe = Ts − Tsat (K)" />
        <Num form={form} name="Csf" label="Surface–fluid constant Csf" />
      </div>
      <Results
        rows={
          r
            ? [
                ['Heat flux q″', fmt(r.q), 'W/m²'],
                ['Boiling coefficient h', fmt(r.h), 'W/(m² K)'],
              ]
            : []
        }
        message={valid ? '' : 'Enter positive properties and excess temperature, with vapour density below liquid density.'}
      />
    </Calc>
  )
}

const ARRANGEMENTS = [
  ['counterflow', 'Counterflow'],
  ['parallel', 'Parallel flow'],
]

function Effectiveness() {
  const form = useForm('heat2.ntu', { arrangement: 'counterflow', UA: '1000', Cmin: '1000', Cmax: '2000', ThIn: '90', TcIn: '20' })
  const arrangement = form.vals.arrangement
  const UA = form.n('UA')
  const Cmin = form.n('Cmin')
  const Cmax = form.n('Cmax')
  const ThIn = form.n('ThIn')
  const TcIn = form.n('TcIn')
  const valid = ok(UA, Cmin, Cmax, ThIn, TcIn) && UA >= 0 && Cmin > 0 && Cmax > 0 && Cmin <= Cmax
  const r = valid ? effectivenessNTU({ UA, Cmin, Cmax, arrangement, ThIn, TcIn }) : null

  return (
    <Calc title="Heat exchanger (effectiveness–NTU)" note="Cmin is the smaller heat capacity rate (W/K), so Cmin must not exceed Cmax. Default: counterflow, NTU 1, Cr 0.5.">
      <div className="eng-inputs">
        <Choice label="Arrangement" value={arrangement} onChange={(v) => form.set('arrangement', v)} options={ARRANGEMENTS} />
        <Num form={form} name="UA" label="Conductance UA (W/K)" />
        <Num form={form} name="Cmin" label="Smaller capacity rate Cmin (W/K)" />
        <Num form={form} name="Cmax" label="Larger capacity rate Cmax (W/K)" />
        <Num form={form} name="ThIn" label="Hot inlet temperature Th,in" />
        <Num form={form} name="TcIn" label="Cold inlet temperature Tc,in" />
      </div>
      <Results
        rows={
          r
            ? [
                ['Capacity ratio Cr', fmt(r.Cr), ''],
                ['Number of transfer units NTU', fmt(r.NTU), ''],
                ['Effectiveness ε', fmt(r.eps), ''],
                ['Heat transfer rate Q', fmt(r.Q), 'W'],
              ]
            : []
        }
        message={valid ? '' : 'Enter UA of zero or more, positive capacity rates with Cmin not above Cmax, and both inlet temperatures.'}
      />
      {r && <ExchangerDiagram arrangement={arrangement} ThIn={ThIn} TcIn={TcIn} Q={r.Q} eps={r.eps} />}
    </Calc>
  )
}

function SemiInfinite() {
  const form = useForm('heat2.semi', { alpha: '1e-5', k: '50', t: '3600', x: '0.01', Ti: '20', Ts: '100' })
  const alpha = form.n('alpha')
  const k = form.n('k')
  const t = form.n('t')
  const x = form.n('x')
  const Ti = form.n('Ti')
  const Ts = form.n('Ts')
  const valid = ok(alpha, k, t, x, Ti, Ts) && alpha > 0 && k > 0 && t > 0 && x >= 0
  const r = valid ? semiInfiniteSolid({ alpha, k, t, x, Ti, Ts }) : null

  return (
    <Calc title="Transient conduction, semi-infinite solid" note="Surface held at Ts from time zero. The surface flux is positive when the solid is hotter than the surface, so it is negative when heat flows into the solid.">
      <div className="eng-inputs">
        <Num form={form} name="alpha" label="Thermal diffusivity α (m²/s)" />
        <Num form={form} name="k" label="Conductivity k (W/(m K))" />
        <Num form={form} name="t" label="Time t (s)" />
        <Num form={form} name="x" label="Depth x (m)" />
        <Num form={form} name="Ti" label="Initial temperature Ti" />
        <Num form={form} name="Ts" label="Surface temperature Ts" />
      </div>
      <Results
        rows={
          r
            ? [
                ['Temperature at depth x and time t', fmt(r.T), 'same unit as Ti'],
                ['Surface heat flux q″', fmt(r.qs), 'W/m²'],
              ]
            : []
        }
        message={valid ? '' : 'Enter positive diffusivity, conductivity and time, a depth of zero or more, and both temperatures.'}
      />
    </Calc>
  )
}

function ViewFactor() {
  const form = useForm('heat2.view', { r1: '1', r2: '1', L: '1' })
  const r1 = form.n('r1')
  const r2 = form.n('r2')
  const L = form.n('L')
  const valid = r1 > 0 && r2 > 0 && L > 0
  const r = valid ? coaxialDisks({ r1, r2, L }) : null

  return (
    <Calc title="View factor between coaxial parallel disks" note="F12 is the fraction of radiation leaving disk 1 that reaches disk 2. Default: equal disks, radius 1, separation 1.">
      <div className="eng-inputs">
        <Num form={form} name="r1" label="Radius of disk 1 r1 (m)" />
        <Num form={form} name="r2" label="Radius of disk 2 r2 (m)" />
        <Num form={form} name="L" label="Separation L (m)" />
      </div>
      <Results
        rows={r ? [['View factor F12', fmt(r.F12), '']] : []}
        message={valid ? '' : 'Enter positive radii and separation.'}
      />
    </Calc>
  )
}
