import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import { fatigueLife, fatigueStress, larsonMillerParameter, larsonMillerTime, brinellToUts, utsToBrinell, trueStressStrain } from '../calc/materials.js'

export default function Materials() {
  return (
    <>
      <Fatigue />
      <Creep />
      <Hardness />
      <TrueStress />
    </>
  )
}

// Stresses in MPa. The steel fatigue fit is a rough approximation, not a design curve.

function Fatigue() {
  const form = useForm('mat.fatigue', { mode: 'life', Sut: '600', Se: '300', f: '0.9', sa: '400', N: '34000' })
  const { mode } = form.vals
  const Sut = form.n('Sut')
  const Se = form.n('Se')
  const f = form.n('f')
  const sa = form.n('sa')
  const N = form.n('N')
  const valid = Sut > 0 && Se > 0 && f > 0 && f <= 1

  let rows = []
  let message = ''
  let warn = ''
  if (!valid) {
    message = 'Enter Sut and Se above zero, and f between 0 and 1.'
  } else if (mode === 'life') {
    if (!(sa > 0)) message = 'Enter a positive stress amplitude.'
    else {
      const r = fatigueLife({ Sut, Se, f, sigmaA: sa })
      rows = [
        ['Constant a', fmt(r.a), 'MPa'],
        ['Exponent b', fmt(r.b), ''],
        ['Cycles to failure N', fmt(r.N), 'cycles'],
      ]
      if (sa >= f * Sut) warn = 'The stress amplitude is at or above f Sut, so the fit does not apply.'
      else if (r.N < 1e3 || r.N > 1e6) warn = 'The life is outside 10³ to 10⁶ cycles, where this fit is least reliable.'
    }
  } else if (!(N > 0)) {
    message = 'Enter a positive life in cycles.'
  } else {
    const s = fatigueStress({ Sut, Se, f, N })
    rows = [['Stress amplitude σa', fmt(s), 'MPa']]
    if (N < 1e3 || N > 1e6) warn = 'The life is outside 10³ to 10⁶ cycles, where this fit is least reliable.'
  }

  return (
    <Calc
      title="Fatigue life (Basquin, steel approximation)"
      note="a = (f Sut)² / Se,  b = −(1/3) log10(f Sut / Se),  N = (σa / a)^(1/b). Se defaults to 0.5 Sut. f is about 0.9 at 10³ cycles."
    >
      <div className="eng-inputs">
        <Choice
          label="Calculate"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['life', 'Life for a stress amplitude'],
            ['stress', 'Stress amplitude for a life'],
          ]}
        />
        <Num form={form} name="Sut" label="Ultimate strength Sut (MPa)" />
        <Num form={form} name="Se" label="Endurance limit Se (MPa)" />
        <Num form={form} name="f" label="Fraction f" />
        {mode === 'life' ? (
          <Num form={form} name="sa" label="Stress amplitude σa (MPa)" />
        ) : (
          <Num form={form} name="N" label="Cycles N" />
        )}
      </div>
      <Results rows={rows} message={message} />
      {warn && <p className="text-error eng-msg">{warn}</p>}
    </Calc>
  )
}

function Creep() {
  const form = useForm('mat.creep', { mode: 'lmp', T: '873', tr: '1000', LMP: '20079', C: '20' })
  const { mode } = form.vals
  const T = form.n('T')
  const tr = form.n('tr')
  const LMP = form.n('LMP')
  const C = form.n('C')
  const valid = T > 0 && ok(C)

  let rows = []
  let message = ''
  if (!valid) message = 'Enter a positive temperature in K and a constant C.'
  else if (mode === 'lmp') {
    if (!(tr > 0)) message = 'Enter a positive rupture time in hours.'
    else rows = [['Larson–Miller parameter LMP', fmt(larsonMillerParameter({ T, tr, C })), '']]
  } else {
    rows = [['Rupture time t_r', fmt(larsonMillerTime({ T, LMP, C })), 'h']]
  }

  return (
    <Calc title="Larson–Miller creep" note="LMP = T (C + log10 t_r), with T in K and t_r in hours. C is usually about 20.">
      <div className="eng-inputs">
        <Choice
          label="Calculate"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['lmp', 'LMP from T and rupture time'],
            ['time', 'Rupture time from T and LMP'],
          ]}
        />
        <Num form={form} name="T" label="Temperature T (K)" />
        <Num form={form} name="C" label="Constant C" />
        {mode === 'lmp' ? (
          <Num form={form} name="tr" label="Rupture time t_r (h)" />
        ) : (
          <Num form={form} name="LMP" label="Larson–Miller parameter LMP" />
        )}
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function Hardness() {
  const form = useForm('mat.hardness', { mode: 'uts', HB: '200', Sut: '690' })
  const { mode } = form.vals
  const HB = form.n('HB')
  const Sut = form.n('Sut')

  let rows = []
  let message = ''
  if (mode === 'uts') {
    if (!(HB > 0)) message = 'Enter a positive Brinell hardness.'
    else rows = [['Tensile strength Sut (approx.)', fmt(brinellToUts({ HB })), 'MPa']]
  } else if (!(Sut > 0)) message = 'Enter a positive tensile strength.'
  else rows = [['Brinell hardness HB (approx.)', fmt(utsToBrinell({ Sut })), '']]

  return (
    <Calc title="Brinell hardness and tensile strength (approximate)" note="Steel only: Sut ≈ 3.45 HB (MPa). Rough estimate, not a substitute for test data.">
      <div className="eng-inputs">
        <Choice
          label="Calculate"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['uts', 'Tensile strength from HB'],
            ['hb', 'HB from tensile strength'],
          ]}
        />
        {mode === 'uts' ? (
          <Num form={form} name="HB" label="Brinell hardness HB" />
        ) : (
          <Num form={form} name="Sut" label="Tensile strength Sut (MPa)" />
        )}
      </div>
      <Results rows={rows} message={message} />
    </Calc>
  )
}

function TrueStress() {
  const form = useForm('mat.true', { sigma: '300', e: '0.1' })
  const sigma = form.n('sigma')
  const e = form.n('e')
  const valid = ok(sigma, e) && e > -1
  const t = valid ? trueStressStrain({ sigma, e }) : null

  return (
    <Calc title="True stress and true strain" note="Before necking only. σt = σ (1 + e),  εt = ln(1 + e). Engineering strain e as a fraction, e.g. 0.1 for 10 %.">
      <div className="eng-inputs">
        <Num form={form} name="sigma" label="Engineering stress σ (MPa)" />
        <Num form={form} name="e" label="Engineering strain e" />
      </div>
      {t ? (
        <Results
          rows={[
            ['True stress σt', fmt(t.sigmaT), 'MPa'],
            ['True strain εt', fmt(t.epsT), ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter numbers, with strain greater than −1." />
      )}
    </Calc>
  )
}
