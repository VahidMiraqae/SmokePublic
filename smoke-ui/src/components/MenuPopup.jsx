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
// reach the row it was opened from. The keyboard moves into it with the arrows, and back to the button when it closes.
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
  useEffect(() => {
    const before = document.activeElement
    if (!box.current.contains(before)) box.current.focus({ preventScroll: true })
    // What the menu opened may have taken the focus already; then it stays there.
    return () => { if (!document.activeElement || document.activeElement === document.body) before?.focus?.({ preventScroll: true }) }
  }, [])
  const onArrow = (e) => {
    if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return
    e.preventDefault()
    const items = [...box.current.querySelectorAll('button:not(:disabled)')]
    const i = items.indexOf(document.activeElement)
    items[e.key === 'ArrowDown' ? (i + 1) % items.length : (i <= 0 ? items.length : i) - 1]?.focus()
  }
  return createPortal(
    <div onClick={(e) => e.stopPropagation()} onDoubleClick={(e) => e.stopPropagation()} onKeyDown={(e) => e.stopPropagation()}>
      <div className="menu-backdrop" onClick={onClose} onContextMenu={(e) => { e.preventDefault(); e.stopPropagation(); onClose() }} />
      <div ref={box} role="menu" tabIndex={-1} onKeyDown={onArrow} className="menu menu-anchored" style={pos ?? { top: 0, left: 0, visibility: 'hidden' }}>{children}</div>
    </div>,
    document.body,
  )
}
