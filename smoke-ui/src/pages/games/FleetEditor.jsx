import { useRef, useState } from 'react'
import { cellName, isFree, placed, randomFleet, rotated, shipStyle, SIZE } from './fleet.js'
import { Sea } from './Sea.jsx'

const STEPS = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }

// Placing the fleet before a Battleship game: drag a ship, click it to turn it, arrow keys
// move the ship that has the focus.
export function FleetEditor({ onReady }) {
  const [fleet, setFleet] = useState(randomFleet)
  const [drag, setDrag] = useState(null)
  const water = useRef(null)

  const without = (index) => fleet.filter((_, i) => i !== index)
  const replace = (index, ship) => setFleet(fleet.map((s, i) => (i === index ? ship : s)))

  const locate = (e) => {
    const box = water.current.getBoundingClientRect()
    return { x: ((e.clientX - box.left) / box.width) * SIZE, y: ((e.clientY - box.top) / box.height) * SIZE }
  }

  const down = (e, index) => {
    if (e.button !== 0) return
    e.currentTarget.setPointerCapture(e.pointerId)
    const { x, y } = locate(e)
    const ship = fleet[index]
    setDrag({ index, ship, gripX: x - (ship.cell % SIZE), gripY: y - Math.floor(ship.cell / SIZE), moved: false })
  }

  const move = (e) => {
    if (!drag) return
    const { x, y } = locate(e)
    const ship = placed(drag.ship, Math.round(x - drag.gripX), Math.round(y - drag.gripY))
    if (ship.cell !== drag.ship.cell) setDrag({ ...drag, ship, moved: true })
  }

  const up = () => {
    if (!drag) return
    if (!drag.moved) replace(drag.index, rotated(fleet[drag.index], without(drag.index)))
    // Dropped onto another ship, it returns to where it was.
    else if (isFree(drag.ship, without(drag.index))) replace(drag.index, drag.ship)
    setDrag(null)
  }

  const key = (e, index) => {
    const step = STEPS[e.key]
    if (!step) return
    e.preventDefault()
    const ship = fleet[index]
    const next = placed(ship, (ship.cell % SIZE) + step[0], Math.floor(ship.cell / SIZE) + step[1])
    if (isFree(next, without(index))) replace(index, next)
  }

  return (
    <div className="gm-placing">
      <Sea label="Your ships" areaRef={water}>
        {fleet.map((original, index) => {
          const held = drag?.index === index ? drag : null
          const ship = held?.ship ?? original
          const blocked = held !== null && !isFree(ship, without(index))
          return (
            <button
              key={index}
              type="button"
              className={`gm-ship${ship.vertical ? ' gm-vertical' : ''}${held ? ' gm-held' : ''}${blocked ? ' gm-blocked' : ''}`}
              style={shipStyle(ship)}
              aria-label={`Ship of ${ship.length} at ${cellName(ship.cell)}, ${ship.vertical ? 'vertical' : 'horizontal'}. Arrow keys move it, Enter turns it.`}
              onPointerDown={(e) => down(e, index)}
              onPointerMove={move}
              onPointerUp={up}
              onPointerCancel={() => setDrag(null)}
              onKeyDown={(e) => key(e, index)}
              // The mouse is handled above; detail is 0 only for keyboard presses.
              onClick={(e) => e.detail === 0 && replace(index, rotated(original, without(index)))}
            />
          )
        })}
      </Sea>
      <p className="gm-hint">Drag a ship to move it, click it to turn it. Your opponent can't see this.</p>
      <div className="gm-row">
        <button type="button" className="btn btn-primary" onClick={() => onReady(fleet)}>Ready</button>
        <button type="button" className="btn btn-secondary" onClick={() => setFleet(randomFleet())}>Shuffle</button>
      </div>
    </div>
  )
}
