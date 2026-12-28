import { useLayoutEffect, useRef, useState } from 'react'

// const [ref, width] = useWidth(): how wide an element is now. A page next to another section or in a Multitask pane has
// less room than the window says, so its layout goes by this and not by a media query.
export function useWidth() {
  const ref = useRef(null)
  const [width, setWidth] = useState(0)
  useLayoutEffect(() => {
    const el = ref.current
    if (!el) return
    setWidth(el.clientWidth)
    const observer = new ResizeObserver(() => setWidth(el.clientWidth))
    observer.observe(el)
    return () => observer.disconnect()
  }, [])
  return [ref, width]
}
