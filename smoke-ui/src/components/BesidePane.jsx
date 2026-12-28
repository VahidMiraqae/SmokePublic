import { useRef, useState } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { ArrowLeftRight, X } from 'lucide-react'
import { navLinks } from '../sections.js'
import { isShown } from '../lib/lanNav.js'

const WIDTH_KEY = 'smoke.beside.width'
const MIN = 20, MAX = 65 // percent of the window's width
const clamp = (v) => Math.min(MAX, Math.max(MIN, v))

// A second section next to the one that is open, so a job that needs two does not mean going back and forth.
// The Multitask page is for fixed sets of up to four. The section runs in a frame, which Layout.jsx draws without the menu.
export default function BesidePane({ to, onChange, allowed }) {
  const [width, setWidth] = useState(() => clamp(Number(localStorage.getItem(WIDTH_KEY)) || 45))
  const [dragging, setDragging] = useState(false)
  const pane = useRef(null)
  const frame = useRef(null)
  const { pathname } = useLocation()
  const navigate = useNavigate()

  const swap = () => {
    // What the frame shows now, which can be a page deeper than the one it was opened with.
    const there = frame.current?.contentWindow?.location.pathname || to
    onChange(pathname)
    navigate(there)
  }
  const drag = (e) => {
    if (!dragging) return
    const room = pane.current.parentElement.getBoundingClientRect()
    setWidth(clamp(((room.right - e.clientX) / room.width) * 100))
  }
  const drop = () => { setDragging(false); localStorage.setItem(WIDTH_KEY, String(width)) }

  const options = navLinks.filter((l) => l.to !== '/multitask' && isShown(l, allowed))
  return (
    <>
      <div className="beside-grip" title="Drag to resize"
        onPointerDown={(e) => { e.currentTarget.setPointerCapture(e.pointerId); setDragging(true) }}
        onPointerMove={drag} onPointerUp={drop} onPointerCancel={drop} />
      <section ref={pane} className="beside" style={{ width: `${width}%` }}>
        <div className="beside-bar">
          <select value={to} onChange={(e) => onChange(e.target.value)} aria-label="Section beside">
            {!options.some((l) => l.to === to) && <option value={to}>{to.slice(1)}</option>}
            {options.map((l) => <option key={l.to} value={l.to}>{l.label}</option>)}
          </select>
          <button className="btn btn-ghost btn-icon btn-sm" onClick={swap} title="Swap the two"><ArrowLeftRight /></button>
          <button className="btn btn-ghost btn-icon btn-sm" onClick={() => onChange(null)} title="Close"><X /></button>
        </div>
        {/* A frame takes the pointer, so it is out of reach while the grip is dragged. */}
        <iframe ref={frame} title="Section beside" src={`${to}?pane=beside`} style={dragging ? { pointerEvents: 'none' } : undefined} />
      </section>
    </>
  )
}
