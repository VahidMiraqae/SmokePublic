import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { createPortal } from 'react-dom'

const GAP = 8

// A menu that opens under its button or at the pointer: const menu = useMenu(), then
//   <button ref={menu.anchorRef} onClick={menu.toggle}>, onContextMenu={menu.openAt} on the row, and
//   {menu.at && <MenuPopup at={menu.at} onClose={menu.close}>...</MenuPopup>}
// The menu lines up with the right edge of its button, or with the left one: useMenu('left').
export function useMenu(side = 'right') {
  const anchorRef = useRef(null)
  const [at, setAt] = useState(null)
  const close = useCallback(() => setAt(null), [])
  const toggle = (e) => {
    e.stopPropagation()
    const r = anchorRef.current.getBoundingClientRect()
    setAt((cur) => (cur ? null : { [side]: r[side], top: r.bottom + 4, above: r.top - 4 }))
  }
  const openAt = (e) => {
    e.preventDefault()
    e.stopPropagation()
    setAt({ left: e.clientX, top: e.clientY, above: e.clientY })
  }
  return { anchorRef, at, toggle, openAt, close }
}

// Drawn on the page itself, so a scrolling list cannot cut it off, and kept inside the window. Clicks in it do not
// reach the row it was opened from.
export default function MenuPopup({ at, onClose, children }) {
  const box = useRef(null)
  const [pos, setPos] = useState(null)
  useLayoutEffect(() => {
    const { offsetWidth: w, offsetHeight: h } = box.current
    const left = Math.max(GAP, Math.min(at.left ?? at.right - w, window.innerWidth - w - GAP))
    const fits = at.top + h <= window.innerHeight - GAP
    setPos({ left, top: fits ? at.top : Math.max(GAP, at.above - h >= GAP ? at.above - h : window.innerHeight - h - GAP) })
  }, [at])
  useEffect(() => {
    const onKey = (e) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose])
  return createPortal(
    <div onClick={(e) => e.stopPropagation()} onDoubleClick={(e) => e.stopPropagation()} onKeyDown={(e) => e.stopPropagation()}>
      <div className="menu-backdrop" onClick={onClose} onContextMenu={(e) => { e.preventDefault(); e.stopPropagation(); onClose() }} />
      <div ref={box} role="menu" className="menu menu-anchored" style={pos ?? { top: 0, left: 0, visibility: 'hidden' }}>{children}</div>
    </div>,
    document.body,
  )
}
