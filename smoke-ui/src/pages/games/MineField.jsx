import { useEffect, useRef, useState } from 'react'

// Cell size in px, so the board fills the page more on small boards.
const cellSize = (cfg) => (cfg.cols <= 9 ? 40 : cfg.cols <= 16 ? 32 : 26)
const NUMBER_COLORS = ['', '#2563eb', '#16a34a', '#dc2626', '#7c3aed', '#b45309', '#0d9488', null, '#6b7280']

function drawBoard(canvas, board, cfg) {
  const { rows, cols } = cfg
  const CELL = cellSize(cfg)
  const dpr = window.devicePixelRatio || 1
  canvas.width = cols * CELL * dpr
  canvas.height = rows * CELL * dpr
  canvas.style.width = `${cols * CELL}px`
  canvas.style.height = `${rows * CELL}px`
  const ctx = canvas.getContext('2d')
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0)

  const style = getComputedStyle(canvas)
  const surface = style.getPropertyValue('--surface').trim() || '#ffffff'
  const border = style.getPropertyValue('--border').trim() || '#cccccc'
  const ink = style.color || '#111111'

  ctx.font = `600 ${Math.round(CELL * 0.6)}px system-ui, sans-serif`
  ctx.textAlign = 'center'
  ctx.textBaseline = 'middle'

  for (let i = 0; i < rows * cols; i++) {
    const x = (i % cols) * CELL
    const y = Math.floor(i / cols) * CELL
    const revealed = board ? board.revealed[i] : 0
    const flagged = board ? board.flagged[i] : 0
    const isMine = board ? board.isMine[i] : 0

    if (revealed && isMine) {
      ctx.fillStyle = '#dc2626'
      ctx.fillRect(x, y, CELL, CELL)
      ctx.fillStyle = '#ffffff'
      ctx.beginPath()
      ctx.arc(x + CELL / 2, y + CELL / 2, CELL * 0.22, 0, Math.PI * 2)
      ctx.fill()
    } else if (revealed) {
      ctx.fillStyle = 'rgba(127, 127, 127, 0.15)'
      ctx.fillRect(x, y, CELL, CELL)
      const n = board.adj[i]
      if (n > 0) {
        ctx.fillStyle = NUMBER_COLORS[n] ?? ink
        ctx.fillText(String(n), x + CELL / 2, y + CELL / 2 + 1)
      }
    } else {
      ctx.fillStyle = surface
      ctx.fillRect(x, y, CELL, CELL)
      if (flagged) {
        ctx.fillStyle = '#dc2626'
        ctx.beginPath()
        ctx.moveTo(x + CELL * 0.3, y + CELL * 0.2)
        ctx.lineTo(x + CELL * 0.75, y + CELL * 0.35)
        ctx.lineTo(x + CELL * 0.3, y + CELL * 0.5)
        ctx.fill()
        ctx.fillStyle = ink
        ctx.fillRect(x + CELL * 0.28, y + CELL * 0.2, 2, CELL * 0.6)
      }
    }

    ctx.strokeStyle = border
    ctx.strokeRect(x + 0.5, y + 0.5, CELL - 1, CELL - 1)
  }
}

// The mine field. `board` is null before the first click; `onReveal` and `onFlag` get the cell under the mouse.
export function MineField({ board, cfg, onReveal, onFlag }) {
  const canvas = useRef(null)

  useEffect(() => { drawBoard(canvas.current, board, cfg) }, [board, cfg])

  const onMouseDown = (e) => {
    const CELL = cellSize(cfg)
    const rect = canvas.current.getBoundingClientRect()
    const c = Math.floor((e.clientX - rect.left) / CELL)
    const r = Math.floor((e.clientY - rect.top) / CELL)
    if (r < 0 || c < 0 || r >= cfg.rows || c >= cfg.cols) return
    if (e.button === 0) onReveal(r * cfg.cols + c)
    if (e.button === 2) onFlag(r * cfg.cols + c)
  }

  return <canvas ref={canvas} className="gm-mines" onMouseDown={onMouseDown} onContextMenu={(e) => e.preventDefault()} />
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
