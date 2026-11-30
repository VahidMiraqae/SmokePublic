import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import { idealGas, gasProcessWork, carnot, ottoEfficiency, braytonEfficiency, sensibleHeat, engineEfficiency } from '../calc/thermo.js'

export default function Thermo() {
  return (
    <>
      <IdealGas />
      <GasProcess />
      <Cycles />
      <Heat />
    </>
  )
}

const GAS_LABELS = {
  P: 'Pressure P (Pa)',
  V: 'Volume V (m³)',
  T: 'Temperature T (K)',
  n: 'Amount n (mol)',
}
const GAS_UNITS = { P: 'Pa', V: 'm³', T: 'K', n: 'mol' }

function IdealGas() {
  const form = useForm('thermo.gas', { solve: 'P', P: '101325', V: '0.0224', T: '273.15', n: '1' })
  const { solve } = form.vals
  const known = ['P', 'V', 'T', 'n'].filter((k) => k !== solve)
  const values = Object.fromEntries(known.map((k) => [k, form.n(k)]))
  const valid = known.every((k) => values[k] > 0)
  const result = valid ? idealGas(values)[solve] : NaN

  return (
    <Calc title="Ideal gas law" note="P V = n R T with R = 8.314 J/(mol K). Pick the quantity to solve for; the others are inputs.">
      <div className="eng-inputs">
        <Choice
          label="Solve for"
          value={solve}
          onChange={(v) => form.set('solve', v)}
          options={Object.keys(GAS_LABELS).map((k) => [k, GAS_LABELS[k]])}
        />
        {known.map((k) => (
          <Num key={k} form={form} name={k} label={GAS_LABELS[k]} />
        ))}
      </div>
      <Results
        rows={[[GAS_LABELS[solve].split(' (')[0], fmt(result), GAS_UNITS[solve]]]}
        message={valid ? '' : 'Enter positive values for the known quantities.'}
      />
    </Calc>
  )
}

const PROCESSES = [
  ['isobaric', 'Isobaric (constant pressure)'],
  ['isothermal', 'Isothermal (ideal gas)'],
  ['polytropic', 'Polytropic, P Vⁿ = constant'],
  ['adiabatic', 'Reversible adiabatic'],
]
const PROCESS_FIELDS = {
  isobaric: ['P1', 'V1', 'V2'],
  isothermal: ['n', 'T1', 'V1', 'V2'],
  polytropic: ['P1', 'V1', 'V2', 'expo'],
  adiabatic: ['P1', 'V1', 'V2', 'gamma'],
}
const PROCESS_LABELS = {
  P1: 'Initial pressure P1 (Pa)',
  V1: 'Initial volume V1 (m³)',
  V2: 'Final volume V2 (m³)',
  n: 'Amount n (mol)',
  T1: 'Temperature T (K)',
  expo: 'Exponent n',
  gamma: 'Heat capacity ratio γ',
}

function GasProcess() {
  const form = useForm('thermo.process', {
    kind: 'isobaric',
    P1: '200000',
    V1: '0.01',
    V2: '0.02',
    n: '1',
    T1: '300',
    expo: '1.3',
    gamma: '1.4',
  })
  const { kind } = form.vals
  const fields = PROCESS_FIELDS[kind]
  const vals = Object.fromEntries(fields.map((k) => [k, form.n(k)]))

  let message = ''
  if (!fields.every((k) => Number.isFinite(vals[k])) || !(vals.V1 > 0 && vals.V2 > 0)) {
    message = 'Enter numbers for every field, with positive volumes.'
  } else if (kind === 'polytropic' && vals.expo === 1) {
    message = 'For an exponent of 1, use the isothermal case.'
  } else if (kind === 'adiabatic' && !(vals.gamma > 1)) {
    message = 'γ must be greater than 1.'
  }

  const W = message
    ? NaN
    : gasProcessWork({
        kind,
        P1: form.n('P1'),
        V1: form.n('V1'),
        V2: form.n('V2'),
        n: form.n('n'),
        T1: form.n('T1'),
        expo: form.n('expo'),
        gamma: form.n('gamma'),
      })

  return (
    <Calc title="Work done by an ideal gas" note="Positive work means the gas expands and does work on its surroundings.">
      <div className="eng-inputs">
        <Choice label="Process" value={kind} onChange={(v) => form.set('kind', v)} options={PROCESSES} />
        {fields.map((k) => (
          <Num key={k} form={form} name={k} label={PROCESS_LABELS[k]} />
        ))}
      </div>
      <Results rows={[['Work done by the gas W', fmt(W), 'J']]} message={message} />
    </Calc>
  )
}

function Cycles() {
  const form = useForm('thermo.cycles', { Th: '800', Tc: '300', r: '8', rp: '10', gamma: '1.4' })
  const Th = form.n('Th')
  const Tc = form.n('Tc')
  const r = form.n('r')
  const rp = form.n('rp')
  const gamma = form.n('gamma')

  const carnotOk = ok(Th, Tc) && Tc > 0 && Th > Tc
  const c = carnotOk ? carnot({ Th, Tc }) : null
  const ottoOk = ok(r, gamma) && r > 1 && gamma > 1
  const braytonOk = ok(rp, gamma) && rp > 1 && gamma > 1

  return (
    <>
      <Calc title="Carnot limit and heat-pump COP" note="Reservoir temperatures in K. The hot reservoir must be hotter than the cold one.">
        <div className="eng-inputs">
          <Num form={form} name="Th" label="Hot reservoir Th (K)" />
          <Num form={form} name="Tc" label="Cold reservoir Tc (K)" />
        </div>
        <Results
          rows={
            c
              ? [
                  ['Carnot efficiency', fmt(c.efficiency * 100), '%'],
                  ['COP as refrigerator', fmt(c.copRefrigerator), ''],
                  ['COP as heat pump', fmt(c.copHeatPump), ''],
                ]
              : []
          }
          message={carnotOk ? '' : 'Enter temperatures in K with Th greater than Tc above 0.'}
        />
      </Calc>
      <Calc title="Air-standard Otto and Brayton cycles" note="Ideal cycles, cold-air assumptions. Use γ = 1.4 for air.">
        <div className="eng-inputs">
          <Num form={form} name="r" label="Otto compression ratio r" />
          <Num form={form} name="rp" label="Brayton pressure ratio rp" />
          <Num form={form} name="gamma" label="Heat capacity ratio γ" />
        </div>
        <Results
          rows={[
            ['Otto efficiency', ottoOk ? fmt(ottoEfficiency({ r, gamma }) * 100) : '—', '%'],
            ['Brayton efficiency', braytonOk ? fmt(braytonEfficiency({ rp, gamma }) * 100) : '—', '%'],
          ]}
          message={ottoOk || braytonOk ? '' : 'Enter ratios above 1 and γ above 1.'}
        />
      </Calc>
    </>
  )
}

function Heat() {
  const form = useForm('thermo.heat', { m: '2', c: '4186', T1: '20', T2: '80', Wnet: '500', Qin: '1500' })
  const m = form.n('m')
  const c = form.n('c')
  const T1 = form.n('T1')
  const T2 = form.n('T2')
  const Wnet = form.n('Wnet')
  const Qin = form.n('Qin')

  const sensibleOk = m >= 0 && c > 0 && ok(T1, T2)
  const Q = sensibleOk ? sensibleHeat({ m, c, T1, T2 }).Q : NaN
  const engineOk = ok(Wnet, Qin) && Qin > 0
  const eng = engineOk ? engineEfficiency({ Wnet, Qin }) : null

  return (
    <>
      <Calc title="Sensible heat" note="Heat added to a substance that changes temperature, with no phase change. c in J/(kg K), e.g. water about 4186.">
        <div className="eng-inputs">
          <Num form={form} name="m" label="Mass m (kg)" />
          <Num form={form} name="c" label="Specific heat c (J/(kg K))" />
          <Num form={form} name="T1" label="Start temperature (°C or K)" />
          <Num form={form} name="T2" label="End temperature (°C or K)" />
        </div>
        <Results rows={[['Heat added Q', fmt(Q), 'J']]} message={sensibleOk ? '' : 'Enter a mass, a positive c, and both temperatures.'} />
      </Calc>
      <Calc title="Heat engine efficiency" note="Work out and heat in over the same cycle.">
        <div className="eng-inputs">
          <Num form={form} name="Wnet" label="Net work out Wnet (J)" />
          <Num form={form} name="Qin" label="Heat in Qin (J)" />
        </div>
        <Results
          rows={eng ? [['Thermal efficiency', fmt(eng.efficiency * 100), '%'], ['Heat rejected Qout', fmt(eng.Qout), 'J']] : []}
          message={engineOk ? '' : 'Enter the work and a positive heat input.'}
        />
      </Calc>
    </>
  )
}
