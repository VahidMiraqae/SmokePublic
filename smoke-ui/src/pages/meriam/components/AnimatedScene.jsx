import { useEffect, useRef, useState } from 'react'
import Whiteboard from './Whiteboard.jsx'
import PlateCanvas from './PlateCanvas.jsx'

// Generic animated diagram. The problem supplies:
//   animated: {
//     params: [{ key, label, min, max, value, step, unit }],   // sliders; first one is played
//     build: (p) => sceneData,   // p = { [key]: number }; returns <PlateCanvas/> data
//     playable: true,            // optional, default true
//   }
// `build` must be a pure function of p. See DIAGRAMS.md.
export default function AnimatedScene({ params, build, playable = true, ...canvas }) {
  const [vals, setVals] = useState(() => Object.fromEntries(params.map((q) => [q.key, q.value])))
  const [playing, setPlaying] = useState(false)
  const dir = useRef(1)
  const first = params[0]

  useEffect(() => {
    if (!playing) return
    let raf
    let last = performance.now()
    const tick = (now) => {
      const dt = (now - last) / 1000
      last = now
      setVals((v) => {
        const span = first.max - first.min
        let x = v[first.key] + dir.current * span * 0.25 * dt
        if (x >= first.max) { x = first.max; dir.current = -1 }
        if (x <= first.min) { x = first.min; dir.current = 1 }
        return { ...v, [first.key]: x }
      })
      raf = requestAnimationFrame(tick)
    }
    raf = requestAnimationFrame(tick)
    return () => cancelAnimationFrame(raf)
  }, [playing, first])

  return (
    <div className="animated-scene">
      <Whiteboard>
        <PlateCanvas {...canvas} {...build(vals)} />
      </Whiteboard>
      <div className="anim-controls">
        {playable && (
          <button type="button" onClick={() => setPlaying((p) => !p)}>
            {playing ? 'Pause' : 'Play'}
          </button>
        )}
        {params.map((q) => (
          <label key={q.key} className="anim-slider">
            <span>{q.label}: {vals[q.key].toFixed(q.step < 1 ? 2 : 0)}{q.unit || ''}</span>
            <input
              type="range"
              min={q.min}
              max={q.max}
              step={q.step ?? (q.max - q.min) / 200}
              value={vals[q.key]}
              onChange={(e) => { setPlaying(false); setVals({ ...vals, [q.key]: Number(e.target.value) }) }}
            />
          </label>
        ))}
      </div>
    </div>
  )
}
