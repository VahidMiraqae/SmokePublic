import { useRef, useState } from 'react'
import { colorOf, pieceName, readBoard, squareName } from './chess.js'
import { PieceIcon } from './PieceIcon.jsx'

const INDEXES = Array.from({ length: 64 }, (_, i) => i)

// The chess board: click or drag to move, arrow-free keyboard play still works because the
// squares are buttons. The rules live in the backend; `legalMoves` only says what may be picked.
// `corner` is the handle that resizes the board.
export function Board({ fen, orientation, legalMoves, lastMove, inCheck, onMove, corner }) {
  const grid = useRef(null)
  const [selected, setSelected] = useState(null)
  const [drag, setDrag] = useState(null)
  const [promotion, setPromotion] = useState(null)

  const board = readBoard(fen)
  const order = orientation === 'white' ? INDEXES : INDEXES.toReversed()
  const side = fen.split(' ')[1] === 'w' ? 'white' : 'black'
  const canStart = (square) => legalMoves.some((m) => m.startsWith(square))
  // A selection only means something while its piece can still move.
  const active = selected && canStart(selected) ? selected : null
  const targets = new Set(active ? legalMoves.filter((m) => m.startsWith(active)).map((m) => m.slice(2, 4)) : [])
  const choosing = promotion && legalMoves.includes(`${promotion.from}${promotion.to}q`) ? promotion : null

  const tryMove = (from, to) => {
    const options = legalMoves.filter((m) => m.startsWith(from + to))
    if (options.length === 0) return false
    setSelected(null)
    if (options.length > 1) setPromotion({ from, to })
    else onMove(options[0])
    return true
  }

  const choose = (square) => {
    if (active && tryMove(active, square)) return
    setSelected(square !== active && canStart(square) ? square : null)
  }

  const locate = (e) => {
    const box = grid.current.getBoundingClientRect()
    const x = (e.clientX - box.left) / box.width
    const y = (e.clientY - box.top) / box.height
    const inside = x >= 0 && x < 1 && y >= 0 && y < 1
    return { x: x * 100, y: y * 100, square: inside ? squareName(order[Math.floor(y * 8) * 8 + Math.floor(x * 8)]) : null }
  }

  const down = (e) => {
    if (e.button !== 0 || choosing) return
    const { x, y, square } = locate(e)
    if (!square) return
    if (canStart(square)) {
      grid.current.setPointerCapture(e.pointerId)
      setDrag({ from: square, x, y, moved: false, wasSelected: active === square })
      setSelected(square)
    } else choose(square)
  }

  const move = (e) => {
    if (!drag) return
    const { x, y } = locate(e)
    setDrag({ ...drag, x, y, moved: drag.moved || Math.hypot(x - drag.x, y - drag.y) > 1 })
  }

  const up = (e) => {
    if (!drag) return
    const { square } = locate(e)
    if (square && square !== drag.from) tryMove(drag.from, square)
    else if (!drag.moved && drag.wasSelected) setSelected(null)
    setDrag(null)
  }

  return (
    <div className="gm-board">
      <div
        className="gm-squares"
        ref={grid}
        role="group"
        aria-label="Chess board"
        onPointerDown={down}
        onPointerMove={move}
        onPointerUp={up}
        onPointerCancel={() => setDrag(null)}
      >
        {order.map((index, position) => {
          const square = squareName(index)
          const piece = board[index]
          const dark = (index + Math.floor(index / 8)) % 2 === 1
          const classes = [
            'gm-square',
            dark ? 'gm-dark' : 'gm-light',
            lastMove && (lastMove.slice(0, 2) === square || lastMove.slice(2, 4) === square) && 'gm-last',
            active === square && 'gm-selected',
            targets.has(square) && (piece ? 'gm-capture' : 'gm-target'),
            inCheck && piece?.toLowerCase() === 'k' && colorOf(piece) === side && 'gm-check',
            canStart(square) && 'gm-movable',
            drag?.moved && drag.from === square && 'gm-lifted',
          ]
          return (
            <button
              key={square}
              type="button"
              className={classes.filter(Boolean).join(' ')}
              aria-label={`${square}${piece ? `, ${pieceName(piece)}` : ''}${targets.has(square) ? ', possible move' : ''}`}
              aria-pressed={active === square}
              // Mouse and touch are handled above; detail is 0 only for keyboard presses.
              onClick={(e) => e.detail === 0 && choose(square)}
            >
              {position % 8 === 0 && <span className="gm-rank">{square[1]}</span>}
              {position >= 56 && <span className="gm-file">{square[0]}</span>}
              {piece && <PieceIcon piece={piece} />}
            </button>
          )
        })}
      </div>
      {corner}
      {drag?.moved && (
        <div className="gm-ghost" style={{ left: `${drag.x}%`, top: `${drag.y}%` }}>
          <PieceIcon piece={board[INDEXES.find((i) => squareName(i) === drag.from)] ?? 'p'} />
        </div>
      )}
      {choosing && (
        <div className="gm-promotion" role="dialog" aria-label="Promote pawn to">
          {['q', 'r', 'b', 'n'].map((p, i) => (
            <button
              key={p}
              type="button"
              autoFocus={i === 0}
              aria-label={pieceName(p).split(' ')[1]}
              onClick={() => {
                setPromotion(null)
                onMove(choosing.from + choosing.to + p)
              }}
            >
              <PieceIcon piece={side === 'white' ? p.toUpperCase() : p} />
            </button>
          ))}
          <button type="button" className="btn btn-ghost gm-quiet" onClick={() => setPromotion(null)}>
            Cancel
          </button>
        </div>
      )}
    </div>
  )
}
