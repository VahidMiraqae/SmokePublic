import { Calc, Choice, Num, Results, fmt, ok, useForm } from '../common.jsx'
import Plot from '../plot.jsx'
import { IsolationDiagram, ShaftDiagram } from '../diagrams.jsx'
import {
  forcedResponse,
  transmissibility,
  stiffnessForTransmissibility,
  baseExcitation,
  shaftCriticalSimply,
  shaftCriticalCantilever,
  permissibleUnbalance,
  balanceCheck,
  torsionalOneDisk,
  torsionalTwoDisks,
  beamFrequency,
  chainModes,
  amplitudeSpectrum,
} from '../calc/vibration.js'

export default function Vibration() {
  return (
    <>
      <Forced />
      <Isolation />
      <Inverse />
      <Base />
      <Critical />
      <Balance />
      <Torsion />
      <Beam />
      <Chain />
      <Spectrum />
    </>
  )
}

// --- 1. Forced response -----------------------------------------------------------

function Forced() {
  const form = useForm('vib.forced', { m: '10', k: '4000', c: '20', F0: '50', w: '15' })
  const m = form.n('m')
  const k = form.n('k')
  const c = form.n('c')
  const F0 = form.n('F0')
  const w = form.n('w')
  const valid = m > 0 && k > 0 && ok(c, F0, w) && c >= 0 && w >= 0
  const r = valid ? forcedResponse({ m, k, c, F0, w }) : null

  const xs = []
  const ys = []
  if (valid) {
    const zeta = c / (2 * Math.sqrt(k * m))
    for (let i = 0; i < 200; i++) {
      const rr = (2.5 * i) / 199
      xs.push(rr)
      ys.push(1 / Math.sqrt((1 - rr * rr) ** 2 + (2 * zeta * rr) ** 2)) // X/(F0/k)
    }
  }

  return (
    <Calc title="Forced response of a spring–mass–damper" note="Response to F0 cos(ωt). The amplitude X is in metres. The phase is the lag of the response behind the force.">
      <div className="eng-inputs">
        <Num form={form} name="m" label="Mass m (kg)" />
        <Num form={form} name="k" label="Stiffness k (N/m)" />
        <Num form={form} name="c" label="Damping c (N·s/m)" />
        <Num form={form} name="F0" label="Force amplitude F0 (N)" />
        <Num form={form} name="w" label="Forcing frequency ω (rad/s)" />
      </div>
      {r ? (
        <>
          <Results
            rows={[
              ['Natural angular frequency ωn', fmt(r.wn), 'rad/s'],
              ['Damping ratio ζ', fmt(r.zeta), ''],
              ['Frequency ratio r = ω/ωn', fmt(r.r), ''],
              ['Amplitude X', fmt(r.X), 'm'],
              ['Phase lag', fmt(r.phaseDeg), 'deg'],
              ['Magnification X/(F0/k)', fmt(r.magnification), ''],
            ]}
          />
          <Plot xs={xs} ys={ys} xLabel="r = ω/ωn" yLabel="X/(F0/k)" />
        </>
      ) : (
        <Results rows={[]} message="Enter positive m and k, and non-negative c, F0 and ω." />
      )}
    </Calc>
  )
}

// --- 2. Isolation and transmissibility ----------------------------------------------

function Isolation() {
  const form = useForm('vib.isolation', { m: '10', k: '4000', c: '20', F0: '50', w: '30' })
  const m = form.n('m')
  const k = form.n('k')
  const c = form.n('c')
  const F0 = form.n('F0')
  const w = form.n('w')
  const valid = m > 0 && k > 0 && ok(c, F0, w) && c >= 0 && w >= 0
  const t = valid ? (() => {
    const wn = Math.sqrt(k / m)
    const zeta = c / (2 * Math.sqrt(k * m))
    const r = w / wn
    return { ...transmissibility({ zeta, r, F0 }), r }
  })() : null

  return (
    <Calc title="Isolation and transmissibility" note="Force transmitted to the support. Isolation needs r above √2, where the transmissibility falls below 1.">
      <div className="eng-inputs">
        <Num form={form} name="m" label="Mass m (kg)" />
        <Num form={form} name="k" label="Stiffness k (N/m)" />
        <Num form={form} name="c" label="Damping c (N·s/m)" />
        <Num form={form} name="F0" label="Force amplitude F0 (N)" />
        <Num form={form} name="w" label="Forcing frequency ω (rad/s)" />
      </div>
      {t ? (
        <Results
          rows={[
            ['Frequency ratio r', fmt(t.r), ''],
            ['Transmissibility TR', fmt(t.TR), ''],
            ['Transmitted force', fmt(t.force), 'N'],
            ['Status', t.isolating, ''],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive m and k, and non-negative c, F0 and ω." />
      )}
      {t && <IsolationDiagram F0={F0} TR={t.TR} force={t.force} r={t.r} />}
    </Calc>
  )
}

// --- 2b. Undamped isolator stiffness for a target TR -----------------------------------

function Inverse() {
  const form = useForm('vib.inverse', { m: '10', w: '30', TR: '0.1' })
  const m = form.n('m')
  const w = form.n('w')
  const TR = form.n('TR')
  const valid = m > 0 && ok(w, TR) && w > 0 && TR > 0 && TR < 1
  const s = valid ? stiffnessForTransmissibility({ m, w, TR }) : null

  return (
    <Calc title="Undamped isolator for a target transmissibility" note="Undamped mount. Target TR must be between 0 and 1.">
      <div className="eng-inputs">
        <Num form={form} name="m" label="Mass m (kg)" />
        <Num form={form} name="w" label="Forcing frequency ω (rad/s)" />
        <Num form={form} name="TR" label="Target transmissibility TR" />
      </div>
      {s ? (
        <Results
          rows={[
            ['Frequency ratio r', fmt(s.r), ''],
            ['Required stiffness k', fmt(s.k), 'N/m'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter a positive m and ω, and a target TR between 0 and 1." />
      )}
    </Calc>
  )
}

// --- 3. Base excitation ------------------------------------------------------------------

function Base() {
  const form = useForm('vib.base', { Y: '0.002', m: '10', k: '4000', c: '20', w: '30' })
  const Y = form.n('Y')
  const m = form.n('m')
  const k = form.n('k')
  const c = form.n('c')
  const w = form.n('w')
  const valid = ok(Y) && Y >= 0 && m > 0 && k > 0 && ok(c, w) && c >= 0 && w >= 0
  const b = valid ? (() => {
    const wn = Math.sqrt(k / m)
    const zeta = c / (2 * Math.sqrt(k * m))
    return baseExcitation({ Y, zeta, r: w / wn })
  })() : null

  return (
    <Calc title="Base excitation" note="The support moves with amplitude Y. Z is the mass motion relative to the support, X is the absolute motion.">
      <div className="eng-inputs">
        <Num form={form} name="Y" label="Base amplitude Y (m)" />
        <Num form={form} name="m" label="Mass m (kg)" />
        <Num form={form} name="k" label="Stiffness k (N/m)" />
        <Num form={form} name="c" label="Damping c (N·s/m)" />
        <Num form={form} name="w" label="Excitation frequency ω (rad/s)" />
      </div>
      {b ? (
        <Results
          rows={[
            ['Relative amplitude Z', fmt(b.Z), 'm'],
            ['Absolute amplitude X', fmt(b.X), 'm'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter a non-negative Y, positive m and k, and non-negative c and ω." />
      )}
    </Calc>
  )
}

// --- 4. Shaft critical speed -------------------------------------------------------------

const SUPPORTS = [
  ['simple', 'Simply supported, disk at distance a'],
  ['cantilever', 'Cantilever, disk at the free end'],
]

function Critical() {
  const form = useForm('vib.critical', { support: 'simple', m: '5', a: '0.4', L: '1', E: '200', I: '5e-8' })
  const { support } = form.vals
  const m = form.n('m')
  const a = form.n('a')
  const L = form.n('L')
  const E = form.n('E')
  const I = form.n('I')
  const isSimple = support === 'simple'
  const base = m > 0 && L > 0 && E > 0 && I > 0
  const valid = base && (isSimple ? a > 0 && a < L : true)
  const c = valid
    ? isSimple
      ? shaftCriticalSimply({ m, a, L, E: E * 1e9, I })
      : shaftCriticalCantilever({ m, L, E: E * 1e9, I })
    : null

  return (
    <Calc title="Shaft critical speed" note="Single disk on a shaft. E in GPa (steel about 200), I in m⁴. Simply supported needs 0 < a < L.">
      <div className="eng-inputs">
        <Choice label="Support" value={support} onChange={(v) => form.set('support', v)} options={SUPPORTS} />
        <Num form={form} name="m" label="Disk mass m (kg)" />
        {isSimple && <Num form={form} name="a" label="Distance from left bearing a (m)" />}
        <Num form={form} name="L" label="Shaft length L (m)" />
        <Num form={form} name="E" label="Young's modulus E (GPa)" />
        <Num form={form} name="I" label="Second moment of area I (m⁴)" />
      </div>
      {c ? (
        <Results
          rows={[
            ['Static deflection δ', fmt(c.delta), 'm'],
            ['Critical angular speed ωc', fmt(c.wc), 'rad/s'],
            ['Critical speed Nc', fmt(c.Nc), 'rpm'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive m, L, E and I. For a simply supported shaft, a must be between 0 and L." />
      )}
      {valid && <ShaftDiagram simple={isSimple} a={a} L={L} m={m} />}
    </Calc>
  )
}

// --- 5. Rotor balancing (ISO 1940 grade G) ------------------------------------------------

const GRADES = [
  ['2.5', 'G2.5 (precision rotors)'],
  ['6.3', 'G6.3 (general rotors)'],
  ['16', 'G16 (crankshaft drives, large machines)'],
  ['40', 'G40 (car wheels and drives)'],
]

function Balance() {
  const form = useForm('vib.balance', { grade: '6.3', M: '20', N: '3000', mu: '5', ru: '100', rc: '150' })
  const grade = Number(form.vals.grade)
  const M = form.n('M')
  const N = form.n('N')
  const mu = form.n('mu')
  const ru = form.n('ru')
  const rc = form.n('rc')
  const valid = M > 0 && N > 0 && ok(mu, ru) && mu >= 0 && ru > 0
  const p = valid ? permissibleUnbalance({ G: grade, N, M }) : null
  const c = p && rc > 0 ? balanceCheck({ Uperm: p.U, mu, ru, rc }) : null

  return (
    <Calc title="Rotor balancing, ISO 1940 grade G" note="Permissible unbalance from the grade G (mm/s) and the service speed N. Enter a measured unbalance to check it and find the correction mass.">
      <div className="eng-inputs">
        <Choice label="Balance grade" value={form.vals.grade} onChange={(v) => form.set('grade', v)} options={GRADES} />
        <Num form={form} name="M" label="Rotor mass M (kg)" />
        <Num form={form} name="N" label="Service speed N (rpm)" />
        <Num form={form} name="mu" label="Measured unbalance mass m_u (g)" />
        <Num form={form} name="ru" label="Radius of unbalance r_u (mm)" />
        <Num form={form} name="rc" label="Correction radius r_c (mm)" />
      </div>
      {p ? (
        <Results
          rows={[
            ['Permissible eccentricity e', fmt(p.e), 'mm'],
            ['Permissible unbalance U', fmt(p.U), 'g mm'],
            ['Measured unbalance', fmt(mu * ru), 'g mm'],
            ['Residual check', c ? (c.pass ? 'Pass' : 'Fail') : '—', ''],
            ['Correction mass m_c', c ? fmt(c.mc) : '—', 'g'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive M and N, a non-negative unbalance mass, and a positive radius r_u." />
      )}
    </Calc>
  )
}

// --- 6. Torsional vibration -------------------------------------------------------------

function Torsion() {
  const form = useForm('vib.torsion', { mode: 'one', Id: '0.5', I1: '0.5', I2: '0.8', d: '0.05', L: '1', G: '79.3' })
  const { mode } = form.vals
  const Id = form.n('Id')
  const I1 = form.n('I1')
  const I2 = form.n('I2')
  const d = form.n('d')
  const L = form.n('L')
  const G = form.n('G')
  const geomOk = d > 0 && L > 0 && G > 0
  let t = null
  if (geomOk && mode === 'one' && Id > 0) t = torsionalOneDisk({ Id, d, L, Gmod: G * 1e9 })
  if (geomOk && mode === 'two' && I1 > 0 && I2 > 0) t = torsionalTwoDisks({ I1, I2, d, L, Gmod: G * 1e9 })

  return (
    <Calc title="Torsional vibration of a shaft" note="Shaft diameter d and length L in m. G in GPa (steel about 79.3). Inertias in kg·m².">
      <div className="eng-inputs">
        <Choice
          label="Layout"
          value={mode}
          onChange={(v) => form.set('mode', v)}
          options={[
            ['one', 'One disk at the free end, other end fixed'],
            ['two', 'Two disks on the shaft'],
          ]}
        />
        {mode === 'one' ? (
          <Num form={form} name="Id" label="Disk inertia I_d (kg·m²)" />
        ) : (
          <>
            <Num form={form} name="I1" label="Disk 1 inertia I1 (kg·m²)" />
            <Num form={form} name="I2" label="Disk 2 inertia I2 (kg·m²)" />
          </>
        )}
        <Num form={form} name="d" label="Shaft diameter d (m)" />
        <Num form={form} name="L" label="Shaft length L (m)" />
        <Num form={form} name="G" label="Shear modulus G (GPa)" />
      </div>
      {t ? (
        <Results
          rows={[
            ['Natural angular frequency ωn', fmt(t.wn), 'rad/s'],
            ['Natural frequency fn', fmt(t.fn), 'Hz'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive shaft size, G and inertias." />
      )}
    </Calc>
  )
}

// --- 7. Beam natural frequencies ----------------------------------------------------------

const BEAM_SUPPORTS = [
  ['cantilever', 'Cantilever (fixed–free)'],
  ['simple', 'Simply supported (pinned–pinned)'],
]

const MODES = [
  ['1', 'Mode 1'],
  ['2', 'Mode 2'],
  ['3', 'Mode 3'],
]

function Beam() {
  const form = useForm('vib.beam', { support: 'cantilever', n: '1', E: '200', I: '8e-6', rho: '7850', A: '0.002', L: '2' })
  const { support } = form.vals
  const n = Number(form.vals.n)
  const E = form.n('E')
  const I = form.n('I')
  const rho = form.n('rho')
  const A = form.n('A')
  const L = form.n('L')
  const valid = E > 0 && I > 0 && rho > 0 && A > 0 && L > 0
  const b = valid ? beamFrequency({ E: E * 1e9, I, rho, A, L, n, support }) : null

  return (
    <Calc title="Beam natural frequencies" note="Euler–Bernoulli beam. E in GPa, I in m⁴, ρ in kg/m³, A in m², L in m. Mode 1 is the lowest.">
      <div className="eng-inputs">
        <Choice label="End conditions" value={support} onChange={(v) => form.set('support', v)} options={BEAM_SUPPORTS} />
        <Choice label="Mode" value={form.vals.n} onChange={(v) => form.set('n', v)} options={MODES} />
        <Num form={form} name="E" label="Young's modulus E (GPa)" />
        <Num form={form} name="I" label="Second moment of area I (m⁴)" />
        <Num form={form} name="rho" label="Density ρ (kg/m³)" />
        <Num form={form} name="A" label="Cross-section area A (m²)" />
        <Num form={form} name="L" label="Beam length L (m)" />
      </div>
      {b ? (
        <Results
          rows={[
            ['Natural angular frequency ωn', fmt(b.wn), 'rad/s'],
            ['Natural frequency fn', fmt(b.fn), 'Hz'],
          ]}
        />
      ) : (
        <Results rows={[]} message="Enter positive E, I, ρ, A and L." />
      )}
    </Calc>
  )
}

// --- 8. Multi-DOF chain ----------------------------------------------------------------------

function Chain() {
  const form = useForm('vib.chain', { masses: '1, 2, 1.5', springs: '1000, 800, 600' })
  const parse = (s) => s.split(/[\s,;]+/).filter(Boolean).map(Number)
  const masses = parse(form.vals.masses)
  const springs = parse(form.vals.springs)
  let res = null
  let message = ''
  if (masses.length === 0 || springs.length === 0) message = 'Enter masses and spring stiffnesses.'
  else if (masses.length > 6) message = 'Use at most 6 masses.'
  else {
    try {
      res = chainModes({ masses, springs })
    } catch (e) {
      message = e.message
    }
  }

  return (
    <Calc title="Multi-degree-of-freedom chain" note="Up to 6 masses in a line. Spring 1 joins ground to mass 1, and spring i joins mass i−1 to mass i. Masses in kg, springs in N/m.">
      <div className="eng-inputs">
        <label className="eng-field eng-wide">
          <span className="eng-label">Masses m (kg), separated by commas</span>
          <input type="text" value={form.vals.masses} onChange={(e) => form.set('masses', e.target.value)} />
        </label>
        <label className="eng-field eng-wide">
          <span className="eng-label">Springs k (N/m), separated by commas</span>
          <input type="text" value={form.vals.springs} onChange={(e) => form.set('springs', e.target.value)} />
        </label>
      </div>
      {res ? (
        <>
          <Results
            rows={res.modes.map((md, i) => [`Mode ${i + 1}: fn`, `${fmt(md.fn)} Hz (ωn ${fmt(md.wn)} rad/s)`, ''])}
          />
          <table className="eng-table">
            <thead>
              <tr>
                <th>Mass</th>
                {res.modes.map((_, i) => (
                  <th key={i}>Mode {i + 1}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {masses.map((_, row) => (
                <tr key={row}>
                  <td>{row + 1}</td>
                  {res.modes.map((md, i) => (
                    <td key={i}>{fmt(md.shape[row])}</td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </>
      ) : (
        <Results rows={[]} message={message} />
      )}
    </Calc>
  )
}

// --- 9. FFT spectrum ------------------------------------------------------------------------

function Spectrum() {
  const form = useForm('vib.fft', { fs: '1000', samples: '', hann: true })
  const fs = form.n('fs')
  const { hann } = form.vals
  const samples = form.vals.samples
    .split(/[\s,;]+/)
    .filter(Boolean)
    .map(Number)
  let s = null
  let message = ''
  if (!(fs > 0)) message = 'Enter a positive sample rate fs.'
  else if (samples.length === 0) message = 'Enter samples, separated by commas or spaces.'
  else if (!samples.every(Number.isFinite)) message = 'Every sample must be a number.'
  else {
    try {
      s = amplitudeSpectrum({ fs, samples, hann })
    } catch (e) {
      message = e.message
    }
  }

  const xs = s ? s.freqs : []
  const ys = s ? s.amps : []

  return (
    <Calc title="FFT amplitude spectrum" note="Up to 4096 samples, zero-padded to a power of two. Amplitude = 2|X_k| / Σw, where w is the window (N without a window).">
      <div className="eng-inputs">
        <Num form={form} name="fs" label="Sample rate fs (Hz)" />
        <label className="eng-field">
          <span className="eng-label">Hann window</span>
          <input type="checkbox" checked={form.vals.hann} onChange={(e) => form.set('hann', e.target.checked)} />
        </label>
        <label className="eng-field eng-wide">
          <span className="eng-label">Samples, separated by commas or spaces</span>
          <input type="text" value={form.vals.samples} onChange={(e) => form.set('samples', e.target.value)} />
        </label>
      </div>
      {s ? (
        <>
          <Results
            rows={[
              ['Dominant frequency', fmt(s.peakFreq), 'Hz'],
              ['Amplitude at dominant frequency', fmt(s.peakAmp), ''],
              ['Frequency resolution fs/N', fmt(s.resolution), 'Hz'],
              ['FFT length N', String(s.N), 'points'],
            ]}
          />
          <Plot xs={xs} ys={ys} xLabel="Frequency (Hz)" yLabel="Amplitude" />
        </>
      ) : (
        <Results rows={[]} message={message} />
      )}
    </Calc>
  )
}
