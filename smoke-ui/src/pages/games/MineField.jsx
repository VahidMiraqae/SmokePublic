import { useEffect, useReducer, useRef, useState } from 'react'
import { useWidth } from '../../lib/useWidth.js'
import { DIFFICULTIES } from '../../lib/minesweeper.js'
import { useBoardSize } from './useBoardSize.jsx'

export const capital = (text) => text[0].toUpperCase() + text.slice(1)
export const MINE_LEVELS = Object.keys(DIFFICULTIES).map((value) => ({ value, label: capital(value) }))

// A square is as large as the room allows, between these sizes in px, or as the player chose. A board that does not fit scrolls.
const MIN_CELL = 20
const MAX_CELL = 72

function drawBoard(canvas, board, { rows, cols }, CELL) {
  const dpr = window.devicePixelRatio || 1
  canvas.width = cols * CELL * dpr
  canvas.height = rows * CELL * dpr
  canvas.style.width = `${cols * CELL}px`
  canvas.style.height = `${rows * CELL}px`
  const ctx = canvas.getContext('2d')
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0)

  const style = getComputedStyle(canvas)
  const color = (name) => style.getPropertyValue(`--gm-${name}`).trim()
  const hidden = color('board-dark'), open = color('board-light'), hit = color('hit'), mark = color('mark')
  const numbers = Array.from({ length: 9 }, (_, n) => (n ? color(`n${n}`) : ''))

  ctx.font = `600 ${Math.round(CELL * 0.6)}px system-ui, sans-serif`
  ctx.textAlign = 'center'
  ctx.textBaseline = 'middle'
  ctx.strokeStyle = 'rgba(255, 255, 255, 0.35)'

  for (let i = 0; i < rows * cols; i++) {
    const x = (i % cols) * CELL
    const y = Math.floor(i / cols) * CELL
    const revealed = board ? board.revealed[i] : 0
    const isMine = board ? board.isMine[i] : 0

    ctx.fillStyle = !revealed ? hidden : isMine ? hit : open
    ctx.fillRect(x, y, CELL, CELL)
    if (revealed && isMine) {
      ctx.fillStyle = '#ffffff'
      ctx.beginPath()
      ctx.arc(x + CELL / 2, y + CELL / 2, CELL * 0.22, 0, Math.PI * 2)
      ctx.fill()
    } else if (revealed && board.adj[i] > 0) {
      ctx.fillStyle = numbers[board.adj[i]]
      ctx.fillText(String(board.adj[i]), x + CELL / 2, y + CELL / 2 + 1)
    } else if (!revealed && board?.flagged[i]) {
      ctx.fillStyle = mark
      ctx.beginPath()
      ctx.moveTo(x + CELL * 0.32, y + CELL * 0.2)
      ctx.lineTo(x + CELL * 0.78, y + CELL * 0.36)
      ctx.lineTo(x + CELL * 0.32, y + CELL * 0.52)
      ctx.fill()
      ctx.fillStyle = '#ffffff'
      ctx.fillRect(x + CELL * 0.28, y + CELL * 0.2, Math.max(2, CELL * 0.06), CELL * 0.62)
    }
    ctx.strokeRect(x + 0.5, y + 0.5, CELL - 1, CELL - 1)
  }
}

// The mine field. `board` is null before the first click; `onReveal` and `onFlag` get the cell under the mouse.
export function MineField({ board, cfg, onReveal, onFlag }) {
  const canvas = useRef(null)
  const [frame, width] = useWidth()
  const size = useBoardSize(`minesweeper-${cfg.cols}x${cfg.rows}`, { min: cfg.cols * MIN_CELL })
  const CELL = Math.min(size.sized.style ? Infinity : MAX_CELL, Math.max(MIN_CELL, Math.floor(width / cfg.cols)))
  // A canvas does not follow the theme by itself.
  const [theme, redraw] = useReducer((n) => n + 1, 0)
  useEffect(() => {
    const observer = new MutationObserver(redraw)
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] })
    return () => observer.disconnect()
  }, [])

  useEffect(() => { if (width) drawBoard(canvas.current, board, cfg, CELL) }, [board, cfg, CELL, width, theme])

  const onMouseDown = (e) => {
    const rect = canvas.current.getBoundingClientRect()
    const c = Math.floor((e.clientX - rect.left) / CELL)
    const r = Math.floor((e.clientY - rect.top) / CELL)
    if (r < 0 || c < 0 || r >= cfg.rows || c >= cfg.cols) return
    if (e.button === 0) onReveal(r * cfg.cols + c)
    if (e.button === 2) onFlag(r * cfg.cols + c)
  }

  return (
    <div ref={size.ref} className={`gm-field${size.sized.className}`} style={{ '--ratio': cfg.cols / cfg.rows, '--most': `${cfg.cols * MAX_CELL}px`, ...size.sized.style }}>
      <div ref={frame} className="gm-scroll">
        <canvas ref={canvas} className="gm-mines" onMouseDown={onMouseDown} onContextMenu={(e) => e.preventDefault()} />
      </div>
      {size.grip}
    </div>
  )
}

// The time now, updated every `ms` while `running`.
export function useNow(ms, running = true) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    if (!running) return
    setNow(Date.now())
    const id = setInterval(() => setNow(Date.now()), ms)
    return () => clearInterval(id)
  }, [ms, running])
  return now
}

export function fmtTime(ms) {
  const t = Math.floor(ms / 1000)
  return `${Math.floor(t / 60)}:${String(t % 60).padStart(2, '0')}`
}
