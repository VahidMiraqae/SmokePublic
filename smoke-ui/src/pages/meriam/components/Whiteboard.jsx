import { useCallback, useEffect, useRef, useState } from 'react'

// Whiteboard around a diagram: zoom (wheel / buttons), pan (Pan tool, middle or
// right mouse drag), and freehand ink with colors and brush sizes. Ink is stored as
// vector strokes in diagram coordinates, so it stays sharp and moves with the image.
// "Clear" removes the ink only; the original diagram is never modified.
const COLORS = ['#111827', '#dc2626', '#2563eb', '#16a34a', '#ea580c', '#9333ea']
const SIZES = [2, 4, 8]
const MIN_K = 0.5
const MAX_K = 8

export default function Whiteboard({ children }) {
  const wrapRef = useRef(null)
  const inkRef = useRef(null)
  const strokes = useRef([])
  const current = useRef(null)
  const drag = useRef(null)
  const viewRef = useRef({ k: 1, x: 0, y: 0 })
  const [view, setViewState] = useState(viewRef.current)
  const [tool, setTool] = useState('pen')
  const [color, setColor] = useState(COLORS[1])
  const [size, setSize] = useState(SIZES[1])
  const [count, setCount] = useState(0)

  const setView = useCallback((v) => {
    viewRef.current = v
    setViewState(v)
  }, [])

  const redraw = useCallback(() => {
    const c = inkRef.current
    if (!c) return
    const dpr = window.devicePixelRatio || 1
    const ctx = c.getContext('2d')
    const { k, x, y } = viewRef.current
    ctx.setTransform(1, 0, 0, 1, 0, 0)
    ctx.clearRect(0, 0, c.width, c.height)
    ctx.setTransform(dpr * k, 0, 0, dpr * k, dpr * x, dpr * y)
    ctx.lineCap = 'round'
    ctx.lineJoin = 'round'
    const all = current.current ? [...strokes.current, current.current] : strokes.current
    for (const s of all) {
      ctx.globalCompositeOperation = s.erase ? 'destination-out' : 'source-over'
      ctx.strokeStyle = s.color
      ctx.fillStyle = s.color
      ctx.lineWidth = s.size
      if (s.pts.length === 1) {
        ctx.beginPath()
        ctx.arc(s.pts[0][0], s.pts[0][1], s.size / 2, 0, Math.PI * 2)
        ctx.fill()
        continue
      }
      ctx.beginPath()
      s.pts.forEach(([px, py], i) => (i ? ctx.lineTo(px, py) : ctx.moveTo(px, py)))
      ctx.stroke()
    }
    ctx.globalCompositeOperation = 'source-over'
  }, [])

  // Keep the ink canvas sized to the viewport.
  useEffect(() => {
    const wrap = wrapRef.current
    const ro = new ResizeObserver(() => {
      const dpr = window.devicePixelRatio || 1
      const c = inkRef.current
      c.width = wrap.clientWidth * dpr
      c.height = wrap.clientHeight * dpr
      redraw()
    })
    ro.observe(wrap)
    return () => ro.disconnect()
  }, [redraw])

  useEffect(redraw, [view, redraw])

  function zoomAt(px, py, factor) {
    const v = viewRef.current
    const k = Math.min(MAX_K, Math.max(MIN_K, v.k * factor))
    const f = k / v.k
    setView({ k, x: px - (px - v.x) * f, y: py - (py - v.y) * f })
  }

  // Wheel zoom needs a non-passive listener to stop page scroll.
  useEffect(() => {
    const el = inkRef.current
    function onWheel(e) {
      e.preventDefault()
      const r = el.getBoundingClientRect()
      zoomAt(e.clientX - r.left, e.clientY - r.top, Math.exp(-e.deltaY * 0.0015))
    }
    el.addEventListener('wheel', onWheel, { passive: false })
    return () => el.removeEventListener('wheel', onWheel)
  })

  function pos(e) {
    const r = inkRef.current.getBoundingClientRect()
    return [e.clientX - r.left, e.clientY - r.top]
  }

  function onDown(e) {
    inkRef.current.setPointerCapture(e.pointerId)
    const [px, py] = pos(e)
    if (tool === 'pan' || e.button === 1 || e.button === 2) {
      drag.current = { pan: true, px, py, v: viewRef.current }
      return
    }
    const v = viewRef.current
    current.current = {
      color,
      size: tool === 'eraser' ? size * 4 : size,
      erase: tool === 'eraser',
      pts: [[(px - v.x) / v.k, (py - v.y) / v.k]],
    }
    drag.current = { pan: false }
    redraw()
  }

  function onMove(e) {
    const d = drag.current
    if (!d) return
    const [px, py] = pos(e)
    if (d.pan) {
      setView({ ...d.v, x: d.v.x + px - d.px, y: d.v.y + py - d.py })
      return
    }
    const v = viewRef.current
    current.current.pts.push([(px - v.x) / v.k, (py - v.y) / v.k])
    redraw()
  }

  function onUp() {
    const d = drag.current
    drag.current = null
    if (d && !d.pan && current.current) {
      strokes.current.push(current.current)
      current.current = null
      setCount(strokes.current.length)
      redraw()
    }
  }

  function undo() {
    strokes.current.pop()
    setCount(strokes.current.length)
    redraw()
  }
  function clearInk() {
    strokes.current = []
    setCount(0)
    redraw()
  }
  function center(factor) {
    const w = wrapRef.current
    zoomAt(w.clientWidth / 2, w.clientHeight / 2, factor)
  }

  return (
    <div className="wb">
      <div className="wb-bar">
        <div className="wb-group">
          {[['pen', 'Pen'], ['eraser', 'Erase'], ['pan', 'Pan']].map(([t, label]) => (
            <button key={t} type="button" className={'wb-btn' + (tool === t ? ' on' : '')} onClick={() => setTool(t)}>
              {label}
            </button>
          ))}
        </div>
        <div className="wb-group">
          {COLORS.map((c) => (
            <button
              key={c}
              type="button"
              aria-label={'Color ' + c}
              className={'wb-swatch' + (color === c && tool !== 'eraser' ? ' on' : '')}
              style={{ background: c }}
              onClick={() => {
                setColor(c)
                if (tool !== 'pen') setTool('pen')
              }}
            />
          ))}
        </div>
        <div className="wb-group">
          {SIZES.map((s) => (
            <button key={s} type="button" aria-label={'Brush ' + s} className={'wb-btn wb-size' + (size === s ? ' on' : '')} onClick={() => setSize(s)}>
              <span style={{ width: s + 3, height: s + 3 }} />
            </button>
          ))}
        </div>
        <div className="wb-group">
          <button type="button" className="wb-btn" onClick={() => center(1 / 1.25)} aria-label="Zoom out">&#8722;</button>
          <span className="wb-zoom">{Math.round(view.k * 100)}%</span>
          <button type="button" className="wb-btn" onClick={() => center(1.25)} aria-label="Zoom in">+</button>
          <button type="button" className="wb-btn" onClick={() => setView({ k: 1, x: 0, y: 0 })}>Reset view</button>
        </div>
        <div className="wb-group">
          <button type="button" className="wb-btn" onClick={undo} disabled={!count}>Undo</button>
          <button type="button" className="wb-btn" onClick={clearInk} disabled={!count}>Clear</button>
        </div>
      </div>
      <div className="wb-view" ref={wrapRef}>
        <div className="wb-stage" style={{ transform: `translate(${view.x}px, ${view.y}px) scale(${view.k})` }}>
          {children}
        </div>
        <canvas
          ref={inkRef}
          className={'wb-ink wb-' + tool}
          onPointerDown={onDown}
          onPointerMove={onMove}
          onPointerUp={onUp}
          onPointerCancel={onUp}
          onContextMenu={(e) => e.preventDefault()}
        />
      </div>
    </div>
  )
}
