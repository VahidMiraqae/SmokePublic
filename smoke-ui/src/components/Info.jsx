import { useId, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { Info as InfoIcon } from 'lucide-react'

const WIDTH = 300
const GAP = 6

// Words that explain, kept out of the way: a small (i) that shows them on hover, on keyboard focus and on a tap.
// Not for a warning, an error or a state: those stay on the page.
export default function Info({ children, id }) {
  const own = useId()
  const button = useRef(null)
  const [at, setAt] = useState(null) // where the text is, or null while it is hidden
  const show = () => {
    const r = button.current.getBoundingClientRect()
    const below = r.bottom + 120 < window.innerHeight
    setAt({
      left: Math.max(8, Math.min(r.left - 12, window.innerWidth - WIDTH - 8)),
      ...(below ? { top: r.bottom + GAP } : { bottom: window.innerHeight - r.top + GAP }),
    })
  }
  const hide = () => setAt(null)
  if (!children) return null
  return (
    <>
      <button ref={button} type="button" className="info" aria-label="What is this?" aria-describedby={id ?? own}
        onMouseEnter={show} onMouseLeave={hide} onFocus={show} onBlur={hide}
        onClick={(e) => { e.preventDefault(); e.stopPropagation(); show() }}>
        <InfoIcon />
      </button>
      {/* Always in the page for a screen reader; drawn over everything while it is asked for. */}
      <span id={id ?? own} hidden>{children}</span>
      {at && createPortal(<div className="info-text" style={{ ...at, maxWidth: WIDTH }}>{children}</div>, document.body)}
    </>
  )
}
