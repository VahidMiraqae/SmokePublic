import { useRef, useState } from 'react'

const STEP = 20 // pixels per arrow key

const read = (key) => {
  const value = Number(localStorage.getItem(key))
  return value > 0 ? value : null
}

// Lets the player choose how wide a board is; its height follows. Without a choice the board fits the window, as games.css
// says. The choice is remembered by `name`, and a smaller window shows the board smaller without forgetting it.
//   ref     goes on the element that is measured, the board itself
//   sized   goes on the element that sets the width: { className, style } with --gm-size, used by .gm-sized in games.css
//   grip    the handle, placed inside an element that ends at the corner of the board
// `follow` is how much the board must grow for its corner to move by one pixel: 2 in a centred row, where half of it
// goes to the other side.
export function useBoardSize(name, { min = 260, follow = 2 } = {}) {
  const key = `smoke-games-size-${name}`
  const ref = useRef(null)
  const drag = useRef(null)
  const [chosen, setChosen] = useState({ key, width: read(key) })
  // Another level of the same game has a board, and a size, of its own.
  const width = chosen.key === key ? chosen.width : read(key)

  const show = (next) => setChosen({ key, width: next === null ? null : Math.max(min, Math.round(next)) })
  const keep = (next) => {
    if (next === null) localStorage.removeItem(key)
    else localStorage.setItem(key, String(Math.max(min, Math.round(next))))
    show(next)
  }
  const measure = () => ref.current.getBoundingClientRect()

  const down = (e) => {
    if (e.button !== 0) return
    e.stopPropagation()
    e.currentTarget.setPointerCapture(e.pointerId)
    const box = measure()
    drag.current = { x: e.clientX, y: e.clientY, width: box.width, ratio: box.width / box.height, moved: false }
  }
  const move = (e) => {
    const d = drag.current
    if (!d) return
    // The corner goes both ways; the longer way of the mouse counts.
    const across = (e.clientX - d.x) * follow
    const downwards = (e.clientY - d.y) * d.ratio
    d.moved = true
    show(d.width + (Math.abs(across) > Math.abs(downwards) ? across : downwards))
  }
  const up = () => {
    const d = drag.current
    drag.current = null
    // What is kept is what the page had room for, so the next drag starts where this one ended.
    if (d?.moved) keep(measure().width)
  }

  const grip = (
    <span
      className="gm-grip" role="slider" tabIndex={0} aria-label="Size of the board" aria-valuemin={min}
      aria-valuenow={width ?? min} aria-valuetext={width ? `${width} pixels` : 'Fits the window'} title="Drag to resize, double click to fit the window"
      onPointerDown={down} onPointerMove={move} onPointerUp={up} onPointerCancel={up}
      onDoubleClick={() => keep(null)}
      onKeyDown={(e) => {
        const step = { ArrowLeft: -STEP, ArrowUp: -STEP, ArrowRight: STEP, ArrowDown: STEP }[e.key]
        if (!step) return
        e.preventDefault()
        // In Chess the arrow keys also step through the moves.
        e.stopPropagation()
        keep(measure().width + step)
      }}
    />
  )
  return { ref, grip, sized: width ? { className: ' gm-sized', style: { '--gm-size': `${width}px` } } : { className: '', style: undefined } }
}
