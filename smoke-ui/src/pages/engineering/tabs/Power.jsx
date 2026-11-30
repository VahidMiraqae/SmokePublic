import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import {
  rankine,
  vaporCompression,
  psychrometrics,
  combustion,
  isentropic,
  normalShock,
  machFromArea,
  eulerWork,
  affinity,
} from '../calc/power.js'

export default function Power() {
  return (
    <>
      <Rankine />
      <Refrigeration />
      <Psychrometrics />
      <Combustion />
      <Flow />
      <Euler />
      <Affinity />
    </>
  )
}

// Pressures in kPa and enthalpies in kJ/kg, as steam and refrigerant tables give them.

function Rankine() {
  const form = useForm('pwr.rankine', { Pc: '10', Pb: '8000', vf: '0.00101', h1: '191.8', h3: '3400', h4: '2300' })
  const Pc = form.n('Pc')
  const Pb = form.n('Pb')
  const vf = form.n('vf')
  const h1 = form.n('h1')
  const h3 = form.n('h3')
  const h4 = form.n('h4')
  const valid = ok(Pc, Pb, vf, h1, h3, h4) && Pc > 0 && Pb > Pc && vf > 0
  const r = valid ? rankine({ Pc, Pb, vf, h1, h3, h4 }) : null

  let rows = []
  let message = ''
  if (!valid) {
    message = 'Enter Pc > 0, Pb above Pc, a positive vf, and the three enthalpies.'
  } else if (!(r.wnet > 0)) {
    message = 'Net work is not positive. Check h3 against h4 and h1.'
  } else {
    rows = [
      ['Pump work wp', fmt(r.wp), 'kJ/kg'],
      ['Enthalpy after pump h2', fmt(r.h2), 'kJ/kg'],
      ['Turbine work wt', fmt(r.wt), 'kJ/kg'],
      ['Heat input qin', fmt(r.qin), 'kJ/kg'],
      ['Net work wnet', fmt(r.wnet), 'kJ/kg'],
      ['Thermal efficiency η', fmt(r.eta * 100), '%'],
      ['Back-work ratio wp/wt', fmt(r.backWorkRatio), ''],
      ['Steam rate', fmt(r.steamRate), 'kg/kWh'],
    ]
  }

  return (
    <Calc
      title="Rankine cycle (ideal)"
      note="Pump work wp = vf (Pb − Pc). h1 is saturated liquid at the condenser exit, h3 the turbine inlet, h4 the turbine exit."
    >
      <div className="eng-inputs">
        <Num form={form} name="Pc" label="Condenser pressure Pc (kPa)" />
        <Num form={form} name="Pb" label="Boiler pressure Pb (kPa)" />
        <Num form={form} name="vf" label="Liquid specific volume vf (m³/kg)" />
        <Num form={form} name="h1" label="Enthalpy h1 (kJ/kg)" />
        <Num form={form} name="h3" label="Turbine inlet h3 (kJ/kg)" />
        <Num form={form} name="h4" label="Turbine exit h4 (kJ/kg)" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Refrigeration() {
  const form = useForm('pwr.refrig', { h1: '250', h2: '280', h3: '100', Q: '10' })
  const h1 = form.n('h1')
  const h2 = form.n('h2')
  const h3 = form.n('h3')
  const Q = form.n('Q')
  const valid = ok(h1, h2, h3, Q) && Q > 0
  const r = valid ? vaporCompression({ h1, h2, h3, Q }) : null

  let rows = []
  let message = ''
  if (!valid) {
    message = 'Enter h1, h2, h3 and a positive capacity Q.'
  } else if (!(r.qL > 0 && r.w > 0)) {
    message = 'Need h1 above h3 (refrigeration effect) and h2 above h1 (compressor work).'
  } else {
    rows = [
      ['Refrigeration effect qL', fmt(r.qL), 'kJ/kg'],
      ['Compressor work w', fmt(r.w), 'kJ/kg'],
      ['COP, refrigerator', fmt(r.copR), ''],
      ['COP, heat pump', fmt(r.copHP), ''],
      ['Mass flow', fmt(r.mdot), 'kg/s'],
      ['Compressor power', fmt(r.power), 'kW'],
    ]
  }

  return (
    <Calc
      title="Vapour-compression refrigeration"
      note="Ideal cycle. h1 is the evaporator outlet, h2 the compressor outlet, h3 the condenser outlet (liquid). h4 = h3. Q is the capacity in kW."
    >
      <div className="eng-inputs">
        <Num form={form} name="h1" label="Evaporator outlet h1 (kJ/kg)" />
        <Num form={form} name="h2" label="Compressor outlet h2 (kJ/kg)" />
        <Num form={form} name="h3" label="Condenser outlet h3 (kJ/kg)" />
        <Num form={form} name="Q" label="Capacity Q (kW)" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Psychrometrics() {
  const form = useForm('pwr.psy', { T: '25', phi: '50', P: '101.325' })
  const T = form.n('T')
  const phi = form.n('phi')
  const P = form.n('P')
  const valid = ok(T, phi, P) && phi > 0 && phi <= 100 && P > 0
  const s = valid ? psychrometrics({ T, phi, P }) : null
  const sane = s !== null && s.pv < P * 1000

  return (
    <Calc
      title="Psychrometrics of moist air"
      note="Dry-bulb T in °C, relative humidity φ in %, total pressure P in kPa. Humidity ratio, enthalpy and volume are per kg of dry air."
    >
      <div className="eng-inputs">
        <Num form={form} name="T" label="Dry-bulb temperature T (°C)" />
        <Num form={form} name="phi" label="Relative humidity φ (%)" />
        <Num form={form} name="P" label="Total pressure P (kPa)" />
      </div>
      {sane ? (
        <Results
          rows={[
            ['Saturation pressure psat', fmt(s.pSat), 'Pa'],
            ['Vapour pressure pv', fmt(s.pv), 'Pa'],
            ['Humidity ratio W', fmt(s.W), 'kg/kg dry air'],
            ['Dew point', fmt(s.Tdp), '°C'],
            ['Enthalpy h', fmt(s.h), 'kJ/kg dry air'],
            ['Specific volume v', fmt(s.v), 'm³/kg dry air'],
          ]}
        />
      ) : (
        <Results
          rows={[]}
          message="Enter T, a relative humidity above 0 and up to 100 %, and a positive pressure. The vapour pressure must stay below the total pressure."
        />
      )}
    </Calc>
  )
}

function Combustion() {
  const form = useForm('pwr.comb', { x: '8', y: '18', excess: '0' })
  const x = form.n('x')
  const y = form.n('y')
  const excess = form.n('excess')
  const valid = ok(x, y, excess) && x >= 0 && y >= 0 && x + y > 0 && excess > -100
  const c = valid ? combustion({ x, y, excess }) : null

  return (
    <Calc
      title="Combustion of CxHy in air"
      note="Complete and stoichiometric, per mole of fuel. Products are the stoichiometric ones; excess air changes only A/F and φ. Adiabatic flame temperature is not included."
    >
      <div className="eng-inputs">
        <Num form={form} name="x" label="Carbon atoms x" />
        <Num form={form} name="y" label="Hydrogen atoms y" />
        <Num form={form} name="excess" label="Excess air (%)" />
      </div>
      {c ? (
        <Results
          rows={[
            ['O2 per mole of fuel', fmt(c.O2), 'mol/mol fuel'],
            ['Air per mole of fuel', fmt(c.airMoles), 'mol/mol fuel'],
            ['A/F stoichiometric', fmt(c.AFst), 'kg/kg'],
            ['A/F actual', fmt(c.AFact), 'kg/kg'],
            ['Equivalence ratio φ', fmt(c.phi), ''],
            ['CO2 in products', fmt(c.CO2), 'mol/mol fuel'],
            ['H2O in products', fmt(c.H2O), 'mol/mol fuel'],
            ['N2 in products', fmt(c.N2), 'mol/mol fuel'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter x ≥ 0, y ≥ 0 with x + y > 0, and excess air above −100 %." />
      )}
    </Calc>
  )
}

const FLOW_MODES = [
  ['isentropic', 'Isentropic ratios at Mach M'],
  ['shock', 'Normal shock, upstream Mach M1'],
  ['area', 'Mach number for a given A/A*'],
]

const BRANCHES = [
  ['sub', 'Subsonic'],
  ['sup', 'Supersonic'],
]

function Flow() {
  const form = useForm('pwr.flow', { mode: 'isentropic', M: '2', g: '1.4', AAstar: '1.6875', branch: 'sub' })
  const { mode, branch } = form.vals
  const M = form.n('M')
  const g = form.n('g')
  const AAstar = form.n('AAstar')

  let rows = []
  let message = ''
  if (!(g > 1)) {
    message = 'Enter a ratio of specific heats above 1.'
  } else if (mode === 'isentropic') {
    if (!(M > 0)) {
      message = 'Enter a Mach number above zero.'
    } else {
      const r = isentropic({ M, g })
      rows = [
        ['Temperature ratio T0/T', fmt(r.T0T), ''],
        ['Pressure ratio p0/p', fmt(r.p0p), ''],
        ['Density ratio ρ0/ρ', fmt(r.rho0rho), ''],
        ['Area ratio A/A*', fmt(r.AAstar), ''],
      ]
    }
  } else if (mode === 'shock') {
    if (!(M >= 1)) {
      message = 'Enter an upstream Mach number of 1 or more.'
    } else {
      const s = normalShock({ M1: M, g })
      rows = [
        ['Downstream Mach M2', fmt(s.M2), ''],
        ['Pressure ratio p2/p1', fmt(s.p2p1), ''],
        ['Temperature ratio T2/T1', fmt(s.T2T1), ''],
        ['Density ratio ρ2/ρ1', fmt(s.rho2rho1), ''],
      ]
    }
  } else if (!(AAstar >= 1)) {
    message = 'Enter an area ratio A/A* of 1 or more.'
  } else {
    try {
      const Mx = machFromArea({ AAstar, g, supersonic: branch === 'sup' })
      rows = [['Mach number M', fmt(Mx), '']]
    } catch (e) {
      message = e.message
    }
  }

  return (
    <Calc
      title="Compressible flow, ideal gas"
      note="Isentropic ratios, normal shock relations, or the Mach number for a given area ratio found by bisection."
    >
      <div className="eng-inputs">
        <Choice label="Calculate" value={mode} onChange={(v) => form.set('mode', v)} options={FLOW_MODES} />
        {mode === 'area' ? (
          <>
            <Num form={form} name="AAstar" label="Area ratio A/A*" />
            <Choice label="Branch" value={branch} onChange={(v) => form.set('branch', v)} options={BRANCHES} />
          </>
        ) : (
          <Num form={form} name="M" label={mode === 'shock' ? 'Upstream Mach number M1 (≥ 1)' : 'Mach number M'} />
        )}
        <Num form={form} name="g" label="Ratio of specific heats γ" />
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Euler() {
  const form = useForm('pwr.euler', { U1: '0', ct1: '0', U2: '100', ct2: '50', mdot: '2' })
  const U1 = form.n('U1')
  const ct1 = form.n('ct1')
  const U2 = form.n('U2')
  const ct2 = form.n('ct2')
  const mdot = form.n('mdot')
  const valid = ok(U1, ct1, U2, ct2, mdot) && mdot >= 0
  const e = valid ? eulerWork({ U1, ct1, U2, ct2, mdot }) : null

  return (
    <Calc
      title="Euler turbine equation"
      note="Specific work w = U2 ct2 − U1 ct1 (m²/s²). Power = mdot w. ct is the whirl (tangential) velocity of the absolute flow."
    >
      <div className="eng-inputs">
        <Num form={form} name="U1" label="Blade speed at inlet U1 (m/s)" />
        <Num form={form} name="ct1" label="Whirl velocity at inlet ct1 (m/s)" />
        <Num form={form} name="U2" label="Blade speed at outlet U2 (m/s)" />
        <Num form={form} name="ct2" label="Whirl velocity at outlet ct2 (m/s)" />
        <Num form={form} name="mdot" label="Mass flow mdot (kg/s)" />
      </div>
      {e ? (
        <Results
          rows={[
            ['Specific work w', fmt(e.w), 'm²/s²'],
            ['Power', fmt(e.power), 'W'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter numeric speeds and whirl velocities, and a mass flow of zero or more." />
      )}
    </Calc>
  )
}

function Affinity() {
  const form = useForm('pwr.affinity', { Q1: '1', H1: '10', P1: '1', N1: '1450', N2: '2900', D1: '0.3', D2: '0.3' })
  const Q1 = form.n('Q1')
  const H1 = form.n('H1')
  const P1 = form.n('P1')
  const N1 = form.n('N1')
  const N2 = form.n('N2')
  const D1 = form.n('D1')
  const D2 = form.n('D2')
  const valid = ok(Q1, H1, P1, N2, D2) && N1 > 0 && N2 >= 0 && D1 > 0 && D2 > 0
  const a = valid ? affinity({ Q1, H1, P1, N1, N2, D1, D2 }) : null

  return (
    <Calc
      title="Affinity laws for pumps, fans and turbines"
      note="Geometrically similar machines, same fluid and efficiency. Q ∝ N D³, H ∝ N² D², P ∝ N³ D⁵. Speed and diameter can be in any consistent unit."
    >
      <div className="eng-inputs">
        <Num form={form} name="Q1" label="Flow Q1" />
        <Num form={form} name="H1" label="Head H1" />
        <Num form={form} name="P1" label="Power P1" />
        <Num form={form} name="N1" label="Speed N1" />
        <Num form={form} name="N2" label="Speed N2" />
        <Num form={form} name="D1" label="Diameter D1" />
        <Num form={form} name="D2" label="Diameter D2" />
      </div>
      {a ? (
        <Results
          rows={[
            ['Flow Q2', fmt(a.Q2), 'as Q1'],
            ['Head H2', fmt(a.H2), 'as H1'],
            ['Power P2', fmt(a.P2), 'as P1'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter numbers, with N1 and D1 above zero, N2 zero or more, and D2 above zero." />
      )}
    </Calc>
  )
}
