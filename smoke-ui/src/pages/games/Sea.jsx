import { cellName, SIZE } from './fleet.js'

// One 10x10 sea grid: the column and row labels, the water, and whatever is drawn on it
// (ships and shots). `onShoot` makes the squares not yet fired at clickable.
// `size` comes from useBoardSize; the sea that has it is measured and carries the handle.
const CELLS = Array.from({ length: SIZE * SIZE }, (_, i) => i)
const LINE = Array.from({ length: SIZE }, (_, i) => i)
const RESULT = (hit) => (hit === null ? 'waiting for the answer' : hit ? 'hit' : 'miss')

export function Sea({ label, shots = [], onShoot, children, areaRef, size }) {
  const last = shots.at(-1)?.cell
  const results = new Map(shots.map((s) => [s.cell, s.hit]))
  return (
    <section ref={size?.ref} className="gm-sea" aria-label={label}>
      <h2>{label}</h2>
      <div className="gm-columns" aria-hidden="true">{LINE.map((i) => <span key={i}>{'ABCDEFGHIJ'[i]}</span>)}</div>
      <div className="gm-rows" aria-hidden="true">{LINE.map((i) => <span key={i}>{i + 1}</span>)}</div>
      <div className={`gm-water${onShoot ? ' gm-aiming' : ''}`} ref={areaRef}>
        {children}
        {CELLS.map((cell) => {
          const shot = results.has(cell)
          const hit = results.get(cell) ?? null
          const classes = ['gm-cell', shot && (hit === null ? 'gm-pending' : hit ? 'gm-hit' : 'gm-miss'), cell === last && 'gm-latest'].filter(Boolean).join(' ')
          const text = `${cellName(cell)}${shot ? `, ${RESULT(hit)}` : ''}`
          return onShoot && !shot ? (
            <button key={cell} type="button" className={classes} aria-label={text} onClick={() => onShoot(cell)} />
          ) : (
            <span key={cell} className={classes} role="img" aria-label={text} />
          )
        })}
      </div>
      {size?.grip}
    </section>
  )
}
