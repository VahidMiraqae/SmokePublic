import { Calc, Num, Results, fmt, ok, useForm } from '../common.jsx'
import Plot from '../plot.jsx'
import { bodeFirstOrder, mohrCircle } from '../calc/stability.js'

export default function Stability() {
  return (
    <>
      <Mohr />
      <BodeFirst />
    </>
  )
}

// --- Mohr's circle, plane stress -------------------------------------------------------

function Mohr() {
  const form = useForm('stab.mohr', { sx: '80e6', sy: '20e6', txy: '40e6' })
  const sx = form.n('sx')
  const sy = form.n('sy')
  const txy = form.n('txy')
  const valid = ok(sx, sy, txy)
  const m = valid ? mohrCircle({ sx, sy, txy }) : null

  return (
    <Calc title="Mohr's circle, plane stress" note="Normal stresses sx, sy and shear txy in Pa. Tension positive. Angle thetaP is measured from the x axis.">
      <div className="eng-inputs">
        <Num form={form} name="sx" label="Normal stress σx (Pa)" />
        <Num form={form} name="sy" label="Normal stress σy (Pa)" />
        <Num form={form} name="txy" label="Shear stress τxy (Pa)" />
      </div>
      {m ? (
        <>
          <Results
            rows={[
              ['Centre C', fmt(m.C), 'Pa'],
              ['Radius R (max in-plane shear)', fmt(m.R), 'Pa'],
              ['Principal stress σ1', fmt(m.s1), 'Pa'],
              ['Principal stress σ2', fmt(m.s2), 'Pa'],
              ['Principal angle θp', fmt(m.thetaP), 'deg'],
              ['von Mises stress σ′', fmt(m.vonMises), 'Pa'],
            ]}
          />
          <Plot
            xs={m.points.map((p) => p[0])}
            ys={m.points.map((p) => p[1])}
            xLabel="Normal stress σ (Pa)"
            yLabel="Shear τ (Pa)"
          />
        </>
      ) : (
        <Results rows={[]} message="Enter sx, sy and txy." />
      )}
    </Calc>
  )
}

// --- First-order Bode, G(s) = K / (tau s + 1) ---------------------------------------------

// Frequencies from 0.01 to 100 times the corner 1/tau, 200 points, spaced evenly in log10 w.
function BodeFirst() {
  const form = useForm('stab.bode1', { K: '1', tau: '1', w: '1' })
  const K = form.n('K')
  const tau = form.n('tau')
  const w = form.n('w')
  const valid = K > 0 && tau > 0 && w > 0
  const at = valid ? bodeFirstOrder({ K, tau, w }) : null

  let xs = []
  let mag = []
  let phase = []
  if (valid) {
    const wc = 1 / tau
    for (let i = 0; i < 200; i++) {
      const wi = wc * Math.pow(10, -2 + (4 * i) / 199)
      const p = bodeFirstOrder({ K, tau, w: wi })
      xs.push(Math.log10(wi))
      mag.push(p.magDb)
      phase.push(p.phaseDeg)
    }
  }

  return (
    <Calc title="Bode plot of K / (τs + 1)" note="Corner frequency 1/τ. Magnitude in dB and phase in degrees, from 0.01 to 100 times the corner.">
      <div className="eng-inputs">
        <Num form={form} name="K" label="Gain K" />
        <Num form={form} name="tau" label="Time constant τ (s)" />
        <Num form={form} name="w" label="Frequency ω (rad/s)" />
      </div>
      {at ? (
        <>
          <Results
            rows={[
              ['Corner frequency 1/τ', fmt(at.corner), 'rad/s'],
              ['Magnitude at ω', fmt(at.magDb), 'dB'],
              ['Phase at ω', fmt(at.phaseDeg), 'deg'],
            ]}
          />
          <Plot xs={xs} ys={mag} xLabel="log10 w (rad/s)" yLabel="Magnitude (dB)" />
          <Plot xs={xs} ys={phase} xLabel="log10 w (rad/s)" yLabel="Phase (deg)" />
        </>
      ) : (
        <Results rows={[]} message="Enter a positive gain, time constant and frequency." />
      )}
    </Calc>
  )
}
