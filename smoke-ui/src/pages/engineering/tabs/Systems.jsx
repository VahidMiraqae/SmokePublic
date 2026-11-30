import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import {
  beltDrive,
  chainDrive,
  affinitySpeed,
  affinityDiameter,
  pumpOperatingPoint,
  npshAvailable,
  cylinder,
  cylinderFlow,
  pipeSizing,
  moistAir,
  carnotCOP,
  idealCOPCheck,
  compressorWork,
  finRectangular,
  viewFactorDisks,
  rayleigh,
  churchillChu,
} from '../calc/systems.js'

export default function Systems() {
  return (
    <>
      <Belt />
      <Chain />
      <Affinity />
      <PumpPoint />
      <Npsh />
      <Cylinder />
      <Pipe />
      <Moist />
      <Refrig />
      <Fin />
      <View />
      <Natural />
    </>
  )
}

// Speeds in rpm, lengths in m, forces in N, mass per length in kg/m.
function Belt() {
  const form = useForm('sys.belt', { d: '0.2', D: '0.4', C: '0.8', n: '1200', m: '0.2', f: '0.3', F1: '800' })
  const d = form.n('d')
  const D = form.n('D')
  const C = form.n('C')
  const n = form.n('n')
  const m = form.n('m')
  const f = form.n('f')
  const F1 = form.n('F1')
  const valid = ok(d, D, C, n, m, f, F1) && d > 0 && D > 0 && C > 0 && n >= 0 && m >= 0 && f >= 0 && F1 >= 0
  const b = valid ? beltDrive({ d, D, C, n, m, f, F1 }) : null
  const good = b && b.valid

  return (
    <Calc
      title="Belt drive (open belt)"
      note="v = π d n / 60. Fc = m v². Wrap φ = π − 2 asin((D − d)/(2C)). Euler ratio F1/F2 = e^(fφ). Power = (F1 − F2) v. Centre distance must be at least (D − d)/2."
    >
      <div className="eng-inputs">
        <Num form={form} name="d" label="Small pulley d (m)" />
        <Num form={form} name="D" label="Large pulley D (m)" />
        <Num form={form} name="C" label="Centre distance C (m)" />
        <Num form={form} name="n" label="Speed n (rpm)" />
        <Num form={form} name="m" label="Belt mass per length m (kg/m)" />
        <Num form={form} name="f" label="Friction coefficient f" />
        <Num form={form} name="F1" label="Tight-side tension F1 (N)" />
      </div>
      {good ? (
        <Results
          rows={[
            ['Belt speed v', fmt(b.v), 'm/s'],
            ['Centrifugal tension Fc', fmt(b.Fc), 'N'],
            ['Angle of wrap φ', fmt(b.phi), 'rad'],
            ['Euler ratio F1/F2', fmt(b.ratio), ''],
            ['Slack-side tension F2', fmt(b.F2), 'N'],
            ['Power transmitted', fmt(b.power), 'W'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive pulley diameters and centre distance, and non-negative speed, mass, friction and tension. The centre distance must be at least (D − d)/2." />
      )}
    </Calc>
  )
}

// Pitch in mm, speed in rpm, centre distance in mm (same unit as pitch).
function Chain() {
  const form = useForm('sys.chain', { N1: '17', N2: '51', p: '12.7', n: '300', C: '500' })
  const N1 = form.n('N1')
  const N2 = form.n('N2')
  const p = form.n('p')
  const n = form.n('n')
  const C = form.n('C')
  const valid = ok(N1, N2, p, n, C) && N1 > 0 && N2 > 0 && p > 0 && n >= 0 && C > 0
  const c = valid ? chainDrive({ N1, N2, p, n, C }) : null

  return (
    <Calc
      title="Chain drive"
      note="Pitch line speed v = N1 p n / 60000 (p in mm). Link estimate L/p = 2C/p + (N1 + N2)/2 + [(N2 − N1)/2π]² (p/C), with C and p in the same unit."
    >
      <div className="eng-inputs">
        <Num form={form} name="N1" label="Driver teeth N1" />
        <Num form={form} name="N2" label="Driven teeth N2" />
        <Num form={form} name="p" label="Pitch p (mm)" />
        <Num form={form} name="n" label="Driver speed n (rpm)" />
        <Num form={form} name="C" label="Centre distance C (mm)" />
      </div>
      {c ? (
        <Results
          rows={[
            ['Pitch line speed v', fmt(c.v), 'm/s'],
            ['Links estimate', fmt(c.links), 'pitches'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive teeth, pitch and centre distance, and a speed of zero or more." />
      )}
    </Calc>
  )
}

// Same machine at a new speed (N ratio) or a new impeller diameter (D ratio).
function Affinity() {
  const form = useForm('sys.affinity', { mode: 'speed', Q1: '0.05', H1: '20', P1: '12000', N1: '1450', N2: '1750', D1: '0.3', D2: '0.33' })
  const { mode } = form.vals
  const Q1 = form.n('Q1')
  const H1 = form.n('H1')
  const P1 = form.n('P1')
  const N1 = form.n('N1')
  const N2 = form.n('N2')
  const D1 = form.n('D1')
  const D2 = form.n('D2')
  const valid = ok(Q1, H1, P1) && (mode === 'speed' ? N1 > 0 && N2 >= 0 : D1 > 0 && D2 > 0)
  const a = valid ? (mode === 'speed' ? affinitySpeed({ Q1, H1, P1, N1, N2 }) : affinityDiameter({ Q1, H1, P1, D1, D2 })) : null

  return (
    <Calc
      title="Pump and fan affinity laws"
      note="Speed change: Q ∝ N, H ∝ N², P ∝ N³. Diameter change at the same speed: Q ∝ D³, H ∝ D², P ∝ D⁵. Same fluid and efficiency."
    >
      <div className="eng-inputs">
        <Choice
          label="Change"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['speed', 'Speed N'],
            ['diam', 'Impeller diameter D'],
          ]}
        />
        <Num form={form} name="Q1" label="Flow Q1 (m³/s)" />
        <Num form={form} name="H1" label="Head H1 (m)" />
        <Num form={form} name="P1" label="Power P1 (W)" />
        {mode === 'speed' ? (
          <>
            <Num form={form} name="N1" label="Speed N1 (rpm)" />
            <Num form={form} name="N2" label="Speed N2 (rpm)" />
          </>
        ) : (
          <>
            <Num form={form} name="D1" label="Diameter D1 (m)" />
            <Num form={form} name="D2" label="Diameter D2 (m)" />
          </>
        )}
      </div>
      {a ? (
        <Results
          rows={[
            ['Flow Q2', fmt(a.Q2), 'm³/s'],
            ['Head H2', fmt(a.H2), 'm'],
            ['Power P2', fmt(a.P2), 'W'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter numbers. Speeds and diameters must be positive, and the new speed zero or more." />
      )}
    </Calc>
  )
}

// System head H = Hstatic + K Q²; pump H = H0 − a Q². Q in m³/s, H in m, N in rpm.
function PumpPoint() {
  const form = useForm('sys.pump', { Hstatic: '10', K: '20000', H0: '40', a: '10000', N: '1450' })
  const Hstatic = form.n('Hstatic')
  const K = form.n('K')
  const H0 = form.n('H0')
  const a = form.n('a')
  const N = form.n('N')
  const valid = ok(Hstatic, K, H0, a, N) && K >= 0 && a >= 0 && K + a > 0 && N >= 0
  const r = valid ? pumpOperatingPoint({ Hstatic, K, H0, a, N }) : null

  return (
    <Calc
      title="Pump operating point and specific speed"
      note="Intersection of system head Hstatic + K Q² with pump curve H0 − a Q²: Q² = (H0 − Hstatic)/(a + K). Ns = N √Q / H^0.75 (rpm, m³/s, m)."
    >
      <div className="eng-inputs">
        <Num form={form} name="Hstatic" label="Static head Hstatic (m)" />
        <Num form={form} name="K" label="System coefficient K (s²/m⁵)" />
        <Num form={form} name="H0" label="Pump shut-off head H0 (m)" />
        <Num form={form} name="a" label="Pump curve coefficient a (s²/m⁵)" />
        <Num form={form} name="N" label="Pump speed N (rpm)" />
      </div>
      {r && r.valid && r.H > 0 ? (
        <Results
          rows={[
            ['Operating flow Q', fmt(r.Q), 'm³/s'],
            ['Operating head H', fmt(r.H), 'm'],
            ['Specific speed Ns', fmt(r.Ns), 'rpm'],
          ]}
        />
      ) : (
        <Results rows={[]} message="No operating point with positive flow. The shut-off head must exceed the static head, and K + a must be positive." />
      )}
    </Calc>
  )
}

// Pressures in Pa, heights and losses in m.
function Npsh() {
  const form = useForm('sys.npsh', { Patm: '101325', Pv: '2339', rho: '998', z: '2', hf: '0.8' })
  const Patm = form.n('Patm')
  const Pv = form.n('Pv')
  const rho = form.n('rho')
  const z = form.n('z')
  const hf = form.n('hf')
  const valid = ok(Patm, Pv, rho, z, hf) && rho > 0 && Patm >= 0 && Pv >= 0 && hf >= 0
  const npsh = valid ? npshAvailable({ Patm, Pv, rho, z, hf }) : NaN

  return (
    <Calc
      title="Net positive suction head available"
      note="NPSHa = (Patm − Pv)/(ρg) + z − hf. z is the free-surface height above the pump centreline (negative if below). Water at 20 °C has Pv ≈ 2339 Pa."
    >
      <div className="eng-inputs">
        <Num form={form} name="Patm" label="Atmospheric pressure Patm (Pa)" />
        <Num form={form} name="Pv" label="Vapour pressure Pv (Pa)" />
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
        <Num form={form} name="z" label="Static head z (m)" />
        <Num form={form} name="hf" label="Suction line loss hf (m)" />
      </div>
      {valid ? (
        <Results rows={[['NPSH available', fmt(npsh), 'm']]} />
      ) : (
        <Results rows={[]} message="Enter a positive density, non-negative pressures and suction loss, and a numeric static head." />
      )}
    </Calc>
  )
}

// Bore D and rod d in m, pressure in Pa, flow in m³/s.
function Cylinder() {
  const form = useForm('sys.cyl', { p: '6000000', D: '0.1', d: '0.05', Q: '0.0006', vt: '0.2', side: 'bore' })
  const { side } = form.vals
  const p = form.n('p')
  const D = form.n('D')
  const d = form.n('d')
  const Q = form.n('Q')
  const vt = form.n('vt')
  const valid = ok(p, Q, vt) && p >= 0 && D > 0 && d >= 0 && d < D && Q >= 0 && vt >= 0
  const c = valid ? cylinder({ p, D, d, Q, side }) : null
  const flow = valid ? cylinderFlow({ v: vt, D, d, side }) : NaN

  return (
    <Calc
      title="Hydraulic cylinder"
      note="Bore side F = p A, rod side F = p (A − Arod). Speed v = Q / A_eff. Required flow for a target speed is Q = v A_eff. Rod diameter must be below the bore."
    >
      <div className="eng-inputs">
        <Choice
          label="Side"
          value={side}
          onChange={(v) => form.set('side', v)}
          options={[
            ['bore', 'Bore side (push)'],
            ['rod', 'Rod side (pull)'],
          ]}
        />
        <Num form={form} name="p" label="Pressure p (Pa)" />
        <Num form={form} name="D" label="Bore diameter D (m)" />
        <Num form={form} name="d" label="Rod diameter d (m)" />
        <Num form={form} name="Q" label="Pump flow Q (m³/s)" />
        <Num form={form} name="vt" label="Target speed v (m/s)" />
      </div>
      {c ? (
        <Results
          rows={[
            ['Effective area', fmt(c.Aeff), 'm²'],
            ['Force F', fmt(c.F), 'N'],
            ['Piston speed for pump flow Q', fmt(c.v), 'm/s'],
            ['Required flow for target speed', fmt(flow), 'm³/s'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter non-negative pressure, flow and target speed, a positive bore, and a rod smaller than the bore." />
      )}
    </Calc>
  )
}

// Velocity V = Q / (pi D²/4). Recommended water range set by the user (default 1 to 3 m/s).
function Pipe() {
  const form = useForm('sys.pipe', { Q: '0.01', D: '0.08', vMin: '1', vMax: '3' })
  const Q = form.n('Q')
  const D = form.n('D')
  const vMin = form.n('vMin')
  const vMax = form.n('vMax')
  const valid = ok(Q, D, vMin, vMax) && Q >= 0 && D > 0 && vMin >= 0 && vMax >= vMin
  const s = valid ? pipeSizing({ Q, D, vMin, vMax }) : null

  return (
    <Calc
      title="Pipe sizing"
      note="Mean velocity V = Q / (π D²/4). Water is often kept at 1 to 3 m/s in suction and discharge lines; set your own limits."
    >
      <div className="eng-inputs">
        <Num form={form} name="Q" label="Flow Q (m³/s)" />
        <Num form={form} name="D" label="Pipe inside diameter D (m)" />
        <Num form={form} name="vMin" label="Lowest recommended velocity (m/s)" />
        <Num form={form} name="vMax" label="Highest recommended velocity (m/s)" />
      </div>
      {s ? (
        <Results
          rows={[
            ['Mean velocity V', fmt(s.V), 'm/s'],
            ['Within recommended range', s.inRange ? 'Yes' : 'No', ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter a non-negative flow, a positive diameter, and a range with the upper limit at or above the lower." />
      )}
    </Calc>
  )
}

// Dry-bulb T in °C, vapour pressure pv in Pa, total pressure P in kPa.
function Moist() {
  const form = useForm('sys.moist', { T: '25', pv: '1266', P: '101.325' })
  const T = form.n('T')
  const pv = form.n('pv')
  const P = form.n('P')
  const valid = ok(T, pv, P) && pv > 0 && P > 0 && pv < P * 1000
  const s = valid ? moistAir({ T, pv, P }) : null

  return (
    <Calc
      title="Moist air: relative humidity, humidity ratio, dew point"
      note="φ = pv / psat. W = 0.622 pv / (P − pv). Dew point by Magnus: α = ln φ + 17.62 T/(243.12 + T), Td = 243.12 α / (17.62 − α). h = 1.006 T + W (2501 + 1.86 T)."
    >
      <div className="eng-inputs">
        <Num form={form} name="T" label="Dry-bulb temperature T (°C)" />
        <Num form={form} name="pv" label="Vapour pressure pv (Pa)" />
        <Num form={form} name="P" label="Total pressure P (kPa)" />
      </div>
      {s ? (
        <Results
          rows={[
            ['Saturation pressure psat', fmt(s.psat), 'Pa'],
            ['Relative humidity φ', fmt(s.phi * 100), '%'],
            ['Humidity ratio W', fmt(s.W), 'kg/kg dry air'],
            ['Dew point Td', fmt(s.Tdp), '°C'],
            ['Enthalpy h', fmt(s.h), 'kJ/kg dry air'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter T, a vapour pressure above 0 and below the total pressure, and a positive total pressure." />
      )}
    </Calc>
  )
}

// Carnot limits use absolute temperatures (K). Compressor work is ideal-gas, isentropic, per kg.
function Refrig() {
  const form = useForm('sys.refrig', { TL: '260', TH: '300', COP: '', cp: '1005', k: '1.4', T1: '280', P1: '100', P2: '400', eta: '0.85' })
  const TL = form.n('TL')
  const TH = form.n('TH')
  const COP = form.n('COP')
  const cp = form.n('cp')
  const k = form.n('k')
  const T1 = form.n('T1')
  const P1 = form.n('P1')
  const P2 = form.n('P2')
  const eta = form.n('eta')
  const valid = ok(TL, TH) && TL > 0 && TH > TL
  const c = valid ? carnotCOP({ TL, TH }) : null
  const check = valid && ok(COP) ? idealCOPCheck({ COP, TL, TH }) : null
  const workOk = ok(cp, k, T1, P1, P2, eta) && cp > 0 && k > 1 && T1 > 0 && P1 > 0 && P2 > 0 && eta > 0 && eta <= 1
  const w = workOk ? compressorWork({ cp, T1, P1, P2, k, eta }) : NaN

  return (
    <Calc
      title="Refrigeration and compressor extras"
      note="Carnot COP_R = TL/(TH − TL), COP_HP = TH/(TH − TL). An actual COP above the Carnot limit is impossible. Compressor work w = cp T1 ((P2/P1)^((k−1)/k) − 1)/η. Air defaults: cp = 1005 J/(kg K), k = 1.4."
    >
      <div className="eng-inputs">
        <Num form={form} name="TL" label="Cold-side temperature TL (K)" />
        <Num form={form} name="TH" label="Hot-side temperature TH (K)" />
        <Num form={form} name="COP" label="Actual COP to check (optional)" />
      </div>
      {c ? (
        <Results
          rows={[
            ['Carnot COP, refrigerator', fmt(c.copR), ''],
            ['Carnot COP, heat pump', fmt(c.copHP), ''],
            ...(check ? [['Actual COP within Carnot limit', check.consistent ? 'Yes' : 'No', '']] : []),
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter TL above 0 K and TH above TL." />
      )}
      <div className="eng-inputs">
        <Num form={form} name="cp" label="Specific heat cp (J/(kg K))" />
        <Num form={form} name="k" label="Ratio of specific heats k" />
        <Num form={form} name="T1" label="Inlet temperature T1 (K)" />
        <Num form={form} name="P1" label="Inlet pressure P1" />
        <Num form={form} name="P2" label="Outlet pressure P2 (same unit as P1)" />
        <Num form={form} name="eta" label="Isentropic efficiency η" />
      </div>
      {workOk ? (
        <Results rows={[['Compressor work w', fmt(w), 'J/kg']]} />
      ) : (
        <Results rows={[]} message="Enter cp > 0, k > 1, positive temperature and pressures, and 0 < η ≤ 1." />
      )}
    </Calc>
  )
}

// SI: h (W/m²K), k (W/mK), thickness t, width w, length L (m), base excess temperature theta (K).
// Rectangular fin, P = 2(w + t), A = w t, corrected length Lc = L + t/2.
function Fin() {
  const form = useForm('sys.fin', { h: '50', k: '200', t: '0.002', w: '0.05', L: '0.03', theta: '60' })
  const h = form.n('h')
  const k = form.n('k')
  const t = form.n('t')
  const w = form.n('w')
  const L = form.n('L')
  const theta = form.n('theta')
  const valid = ok(h, k, theta) && h > 0 && k > 0 && t > 0 && w > 0 && L >= 0
  const f = valid ? finRectangular({ h, k, t, w, L, theta }) : null

  return (
    <Calc
      title="Straight rectangular fin"
      note="m = √(hP/(kA)), Lc = L + t/2, η = tanh(m Lc)/(m Lc), q = √(hPkA) θb tanh(m Lc). θb is the base temperature excess over the air."
    >
      <div className="eng-inputs">
        <Num form={form} name="h" label="Convection coefficient h (W/(m² K))" />
        <Num form={form} name="k" label="Fin conductivity k (W/(m K))" />
        <Num form={form} name="t" label="Fin thickness t (m)" />
        <Num form={form} name="w" label="Fin width w (m)" />
        <Num form={form} name="L" label="Fin length L (m)" />
        <Num form={form} name="theta" label="Base excess temperature θb (K)" />
      </div>
      {f ? (
        <Results
          rows={[
            ['Fin parameter m', fmt(f.m), '1/m'],
            ['Corrected length Lc', fmt(f.Lc), 'm'],
            ['Fin efficiency η', fmt(f.eta), ''],
            ['Fin heat rate q', fmt(f.q), 'W'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive h, k, thickness, width, and base excess temperature, and a length of zero or more." />
      )}
    </Calc>
  )
}

// Coaxial parallel disks of radii r1 and r2 separated by L (same length unit).
function View() {
  const form = useForm('sys.view', { r1: '0.1', r2: '0.2', L: '0.3' })
  const r1 = form.n('r1')
  const r2 = form.n('r2')
  const L = form.n('L')
  const valid = ok(r1, r2, L) && r1 > 0 && r2 > 0 && L > 0
  const v = valid ? viewFactorDisks({ r1, r2, L }) : null

  return (
    <Calc
      title="View factor, coaxial parallel disks"
      note="R1 = r1/L, R2 = r2/L, S = 1 + (1 + R2²)/R1². F12 = ½ [S − √(S² − 4 (r2/r1)²)]."
    >
      <div className="eng-inputs">
        <Num form={form} name="r1" label="Radius r1 (m)" />
        <Num form={form} name="r2" label="Radius r2 (m)" />
        <Num form={form} name="L" label="Separation L (m)" />
      </div>
      {v && v.valid ? (
        <Results rows={[['View factor F12', fmt(v.F12), '']]} />
      ) : (
        <Results rows={[]} message="Enter positive radii and separation." />
      )}
    </Calc>
  )
}

// Vertical plate. Temperatures in °C; fluid properties at the film temperature (air defaults near 300 K).
function Natural() {
  const form = useForm('sys.natural', { Ts: '80', Tinf: '20', L: '0.5', k: '0.0263', nu: '0.00001589', alpha: '0.00002251', Pr: '0.7078' })
  const Ts = form.n('Ts')
  const Tinf = form.n('Tinf')
  const L = form.n('L')
  const k = form.n('k')
  const nu = form.n('nu')
  const alpha = form.n('alpha')
  const Pr = form.n('Pr')
  const valid = ok(Ts, Tinf, L, k, nu, alpha, Pr) && L > 0 && k > 0 && nu > 0 && alpha > 0 && Pr > 0
  const Tf = valid ? (Ts + Tinf) / 2 + 273.15 : NaN
  const Ra = valid ? rayleigh({ beta: 1 / Tf, dT: Ts - Tinf, L, nu, alpha }) : NaN
  const c = valid && Ra > 0 ? churchillChu({ Ra, Pr, k, L }) : null

  return (
    <Calc
      title="Natural convection, vertical plate (Churchill–Chu)"
      note="Ra = g β ΔT L³/(ν α), β = 1/T_film (ideal gas, K). Nu = {0.825 + 0.387 Ra^(1/6)/[1 + (0.492/Pr)^(9/16)]^(8/27)}², h = Nu k / L. Defaults are air near 300 K."
    >
      <div className="eng-inputs">
        <Num form={form} name="Ts" label="Surface temperature Ts (°C)" />
        <Num form={form} name="Tinf" label="Ambient temperature T∞ (°C)" />
        <Num form={form} name="L" label="Plate height L (m)" />
        <Num form={form} name="k" label="Conductivity k (W/(m K))" />
        <Num form={form} name="nu" label="Kinematic viscosity ν (m²/s)" />
        <Num form={form} name="alpha" label="Thermal diffusivity α (m²/s)" />
        <Num form={form} name="Pr" label="Prandtl number Pr" />
      </div>
      {c ? (
        <Results
          rows={[
            ['Rayleigh number Ra', fmt(Ra), ''],
            ['Nusselt number Nu', fmt(c.Nu), ''],
            ['Convection coefficient h', fmt(c.h), 'W/(m² K)'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive length and fluid properties, and a surface hotter than the ambient for a positive Rayleigh number." />
      )}
    </Calc>
  )
}
