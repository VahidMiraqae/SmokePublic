import { useEffect, useMemo, useRef, useState } from 'react'
import PageHeader from '../../components/PageHeader.jsx'
import { kvGet, kvSet } from '../../lib/serverStore.js'
import GearCanvas, { DEFAULT_OVERLAYS } from './GearCanvas.jsx'
import { computeGear } from './geometry/gear.js'
import { computeMesh } from './geometry/mesh.js'
import { deg, rad } from './geometry/involute.js'
import { bandWheel, moduleWheel, SPEED_BANDS, snapTo } from './wheel.js'
import { buildDxf, gearBody } from './geometry/dxf.js'
import './gear.css'

// "Spur Gear Studio" section: mounted at /gears by main.jsx. Two-gear involute
// geometry and kinematics, ported from the standalone Spur Gear Studio app.
// All styles are scoped under .gear-studio (see gear.css).

const DEF = {
  m: 2,
  alphaDeg: 20,
  z1: 20,
  x1: 0,
  bore1: 12,
  z2: 32,
  x2: 0,
  bore2: 16,
  n1: 60,
  dir: 1,
  running: true,
  autoA: true,
  aUser: 52,
  exScope: 'pair',
  exTol: 0.001,
  exRef: false,
}

const STORAGE_KEY = 'ashort.gear.params'

// Restore saved parameters; missing or wrongly typed values fall back to the defaults
function loadParams() {
  const saved = kvGet(STORAGE_KEY, {})
  const out = { ...DEF }
  for (const k of Object.keys(DEF)) {
    if (typeof saved[k] === typeof DEF[k]) out[k] = saved[k]
  }
  return out
}

const fmt = (x, d = 2) => (Number.isFinite(x) ? x.toFixed(d) : '—')

function Field({ label, value, onChange, step = 1, min, max, wheel }) {
  const ref = useRef(null)
  const latest = useRef({ value, onChange, step, min, max, wheel })
  latest.current = { value, onChange, step, min, max, wheel }

  useEffect(() => {
    const el = ref.current
    if (!el) return
    const onWheel = (e) => {
      if (e.deltaY === 0) return
      e.preventDefault()
      const cur = latest.current
      const dir = e.deltaY < 0 ? 1 : -1
      let next = cur.wheel ? cur.wheel(cur.value, dir) : snapTo(cur.value + dir * cur.step, cur.step)
      if (cur.min !== undefined) next = Math.max(cur.min, next)
      if (cur.max !== undefined) next = Math.min(cur.max, next)
      if (next === cur.value) return
      latest.current = { ...cur, value: next }
      cur.onChange(next)
    }
    el.addEventListener('wheel', onWheel, { passive: false })
    return () => el.removeEventListener('wheel', onWheel)
  }, [])

  return (
    <label className="gs-field">
      <span className="gs-flabel">{label}</span>
      <input
        ref={ref}
        className="gs-fnum"
        type="number"
        value={value}
        step={step}
        min={min}
        max={max}
        onChange={(e) => {
          const v = e.target.valueAsNumber
          if (Number.isNaN(v)) return
          onChange(v)
        }}
      />
    </label>
  )
}

export default function GearStudio() {
  const [p, setP] = useState(loadParams)
  const [overlays, setOverlays] = useState(DEFAULT_OVERLAYS)
  const set = (patch) => setP((prev) => ({ ...prev, ...patch }))

  const wheelCenter = (v, dir) => snapTo(v + dir * p.m / 2, p.m / 2)

  useEffect(() => {
    kvSet(STORAGE_KEY, p)
  }, [p])

  const { g1, g2, mesh } = useMemo(() => {
    const g1 = computeGear({ z: p.z1, m: p.m, alpha: rad(p.alphaDeg), x: p.x1, bore: p.bore1 })
    const g2 = computeGear({ z: p.z2, m: p.m, alpha: rad(p.alphaDeg), x: p.x2, bore: p.bore2 })
    const mesh = computeMesh(g1, g2, p.autoA ? null : p.aUser)
    return { g1, g2, mesh }
  }, [p.z1, p.x1, p.bore1, p.z2, p.x2, p.bore2, p.m, p.alphaDeg, p.autoA, p.aUser])

  const warnings = useMemo(() => {
    const w = []
    const zmin = Math.ceil(2 / Math.sin(rad(p.alphaDeg)) ** 2 - 1e-9)
    for (const [g, name] of [[g1, 'Gear 1'], [g2, 'Gear 2']]) {
      if (g.z < zmin && g.x < 0.25)
        w.push({ level: 'warn', text: `${name}: z = ${g.z} < ~${zmin} → likely undercut (fillet not modeled)` })
      if (g.tipBelowBase) w.push({ level: 'err', text: `${name}: tip circle inside base circle` })
      else if (g.tipThk <= 0) w.push({ level: 'err', text: `${name}: no tooth tip — increase z or profile shift` })
      else if (g.tipThk < 0.3 * g.m) w.push({ level: 'warn', text: `${name}: thin tooth tip (${fmt(g.tipThk)} mm)` })
    }
    if (mesh.a < mesh.aStd - 1e-9)
      w.push({ level: 'err', text: `center distance below standard a₀ = ${fmt(mesh.aStd)} mm → teeth interfere` })
    if (mesh.contactRatio < 1)
      w.push({ level: 'err', text: `contact ratio ${fmt(mesh.contactRatio)} < 1 → meshing breaks (no continuous transmission)` })
    else if (mesh.contactRatio < 1.2)
      w.push({ level: 'warn', text: `low contact ratio ${fmt(mesh.contactRatio)}` })
    return w
  }, [g1, g2, mesh, p.alphaDeg])

  // Export: the same gears, sampled to the chosen deviation (mm)
  const exTol = Math.min(0.1, Math.max(0.0001, p.exTol))
  const exportGears = useMemo(() => {
    const opts = { tol: exTol }
    return {
      g1: computeGear({ z: p.z1, m: p.m, alpha: rad(p.alphaDeg), x: p.x1, bore: p.bore1 }, opts),
      g2: computeGear({ z: p.z2, m: p.m, alpha: rad(p.alphaDeg), x: p.x2, bore: p.bore2 }, opts),
    }
  }, [p.z1, p.x1, p.bore1, p.z2, p.x2, p.bore2, p.m, p.alphaDeg, exTol])
  const withG1 = p.exScope !== 'g2'
  const withG2 = p.exScope !== 'g1'
  const pair = withG1 && withG2
  const exportPoints = (withG1 ? exportGears.g1.outline.length : 0) + (withG2 ? exportGears.g2.outline.length : 0)

  function exportDxf() {
    const bodies = []
    // A meshed pair is placed as it meshes (contact phase), gear 2 at the centre distance
    if (withG1) bodies.push(gearBody(exportGears.g1, { prefix: 'G1', rot: pair ? mesh.theta1_0 : 0, reference: p.exRef }))
    if (withG2) bodies.push(gearBody(exportGears.g2, { prefix: 'G2', dx: pair ? mesh.a : 0, rot: pair ? mesh.theta2_0 : 0, reference: p.exRef }))
    const name = pair
      ? `spur-gears-m${p.m}-z${p.z1}-z${p.z2}.dxf`
      : withG1 ? `spur-gear1-m${p.m}-z${p.z1}.dxf` : `spur-gear2-m${p.m}-z${p.z2}.dxf`
    // Same download as Notes: a Blob behind a temporary link
    const url = URL.createObjectURL(new Blob([buildDxf(bodies)], { type: 'application/dxf' }))
    const a = document.createElement('a')
    a.href = url
    a.download = name
    a.click()
    setTimeout(() => URL.revokeObjectURL(url), 1000)
  }

  const n2 = (-p.n1 * p.z1) / p.z2
  const v = ((2 * Math.PI * p.n1) / 60) * mesh.r1w / 1000
  const fm = (p.n1 * p.z1) / 60

  return (
    <div className="gear-studio">
      <PageHeader title="Spur Gear Studio" subtitle="2-D involute spur gears · geometry & kinematics" />
      <div className="gs-body">
        <aside className="gs-panel">
          <section className="gs-section">
            <h3 className="gs-title">Common</h3>
            <div className="gs-row">
              <Field label="Module m (mm)" value={p.m} step={0.5} min={0.5} max={30} wheel={moduleWheel} onChange={(v) => set({ m: v })} />
              <div className="gs-field">
                <span className="gs-flabel">Pressure angle α</span>
                <div className="gs-seg">
                  {[14.5, 20, 25].map((a) => (
                    <button key={a} className={p.alphaDeg === a ? 'gs-on' : ''} onClick={() => set({ alphaDeg: a })}>
                      {a}°
                    </button>
                  ))}
                </div>
              </div>
            </div>
            <div className="gs-row">
              <Field label="Speed n₁ (rpm)" value={p.n1} step={0.5} min={0.5} max={1000} wheel={(v, dir) => bandWheel(v, dir, SPEED_BANDS)} onChange={(v) => set({ n1: v })} />
              <Field
                label="Center dist. a (mm)"
                value={p.autoA ? mesh.aStd : p.aUser}
                step={0.5}
                min={0.1}
                wheel={wheelCenter}
                onChange={(v) => set({ aUser: v, autoA: false })}
              />
            </div>
            <label className="gs-check">
              <input
                type="checkbox"
                checked={p.autoA}
                onChange={(e) => {
                  if (e.target.checked) set({ autoA: true })
                  else set({ autoA: false, aUser: mesh.aStd })
                }}
              />
              standard center distance a₀ = {fmt(mesh.aStd)} mm
            </label>
          </section>

          <section className="gs-section">
            <h3 className="gs-title">Gear 1 · driver</h3>
            <div className="gs-row">
              <Field label="Teeth z₁" value={p.z1} step={1} min={3} max={150} onChange={(v) => set({ z1: Math.round(v) })} />
              <Field label="Shift x₁" value={p.x1} step={0.05} min={-0.5} max={1.5} onChange={(v) => set({ x1: v })} />
              <Field label="Bore ⌀ (mm)" value={p.bore1} step={1} min={0} max={60} onChange={(v) => set({ bore1: v })} />
            </div>
          </section>

          <section className="gs-section">
            <h3 className="gs-title">Gear 2 · driven</h3>
            <div className="gs-row">
              <Field label="Teeth z₂" value={p.z2} step={1} min={3} max={150} onChange={(v) => set({ z2: Math.round(v) })} />
              <Field label="Shift x₂" value={p.x2} step={0.05} min={-0.5} max={1.5} onChange={(v) => set({ x2: v })} />
              <Field label="Bore ⌀ (mm)" value={p.bore2} step={1} min={0} max={60} onChange={(v) => set({ bore2: v })} />
            </div>
          </section>

          <section className="gs-section">
            <h3 className="gs-title">Derived — gear geometry (mm)</h3>
            <table className="gs-kv">
              <thead>
                <tr><th></th><th>G1</th><th>G2</th></tr>
              </thead>
              <tbody>
                <tr><td>Pitch ⌀ d</td><td>{fmt(g1.r * 2)}</td><td>{fmt(g2.r * 2)}</td></tr>
                <tr><td>Tip ⌀ da</td><td>{fmt(g1.ra * 2)}</td><td>{fmt(g2.ra * 2)}</td></tr>
                <tr><td>Root ⌀ df</td><td>{fmt(g1.rf * 2)}</td><td>{fmt(g2.rf * 2)}</td></tr>
                <tr><td>Base ⌀ db</td><td>{fmt(g1.rb * 2)}</td><td>{fmt(g2.rb * 2)}</td></tr>
                <tr><td>Tooth thick. s</td><td>{fmt(g1.toothThk)}</td><td>{fmt(g2.toothThk)}</td></tr>
                <tr><td>Tip thick. sa</td><td>{fmt(g1.tipThk)}</td><td>{fmt(g2.tipThk)}</td></tr>
                <tr><td>Tip angle αa</td><td>{fmt(deg(g1.alphaA), 1)}°</td><td>{fmt(deg(g2.alphaA), 1)}°</td></tr>
              </tbody>
            </table>
          </section>

          <section className="gs-section">
            <h3 className="gs-title">Derived — mesh &amp; kinematics</h3>
            <table className="gs-kv2">
              <tbody>
                <tr><td>Center distance a</td><td>{fmt(mesh.a)} mm</td></tr>
                <tr><td>Standard a₀</td><td>{fmt(mesh.aStd)} mm</td></tr>
                <tr><td>Operating angle α′</td><td>{fmt(deg(mesh.alphaW), 2)}°</td></tr>
                <tr><td>Ratio i = z₂/z₁</td><td>{fmt(mesh.ratio, 3)}</td></tr>
                <tr><td>Output speed n₂</td><td>{fmt(n2, 1)} rpm</td></tr>
                <tr><td>Pitch-line speed v</td><td>{fmt(v)} m/s</td></tr>
                <tr><td>Mesh frequency</td><td>{fmt(fm, 1)} Hz</td></tr>
                <tr><td>Contact ratio εα</td><td>{fmt(mesh.contactRatio)}</td></tr>
                <tr><td>Backlash (normal)</td><td>{fmt(mesh.backlash, 3)} mm</td></tr>
              </tbody>
            </table>
          </section>

          <section className="gs-section">
            <h3 className="gs-title">Export · DXF</h3>
            <div className="gs-row">
              <div className="gs-field">
                <span className="gs-flabel">Gears</span>
                <select className="gs-select" value={p.exScope} onChange={(e) => set({ exScope: e.target.value })}>
                  <option value="pair">Meshed pair</option>
                  <option value="g1">Gear 1</option>
                  <option value="g2">Gear 2</option>
                </select>
              </div>
              <Field
                label="Max deviation (mm)"
                value={p.exTol}
                step={0.0001}
                min={0.0001}
                max={0.1}
                wheel={(v, dir) => Number((dir > 0 ? v * 1.5 : v / 1.5).toPrecision(2))}
                onChange={(v) => set({ exTol: v })}
              />
            </div>
            <label className="gs-check">
              <input type="checkbox" checked={p.exRef} onChange={(e) => set({ exRef: e.target.checked })} />
              reference circles (for drawings, not extrusion)
            </label>
            <div className="gs-row gs-export">
              <button className="btn btn-primary" onClick={exportDxf}>Export DXF</button>
              <span className="gs-hint">{exportPoints.toLocaleString('en-US')} points</span>
            </div>
          </section>

          {warnings.length > 0 && (
            <div className="gs-warns">
              {warnings.map((w, i) => (
                <div key={i} className={'gs-warn' + (w.level === 'err' ? ' gs-err' : '')}>
                  {w.text}
                </div>
              ))}
            </div>
          )}
        </aside>

        <GearCanvas
          g1={g1}
          g2={g2}
          mesh={mesh}
          n1={p.n1}
          dir={p.dir}
          running={p.running}
          overlays={overlays}
          setOverlays={setOverlays}
          setRunning={(b) => set({ running: b })}
          setN1={(n) => set({ n1: n })}
          setDir={(d) => set({ dir: d })}
        />
      </div>
    </div>
  )
}
