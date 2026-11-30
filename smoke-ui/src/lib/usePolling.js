import { useEffect, useRef, useState } from 'react'

// Runs `fn` every `ms` milliseconds, but skips ticks while the page is hidden.
// `fn` is read through a ref, so an inline function does not restart the timer on every render.
//
//   usePollWhenVisible(load, 10000)
export function usePollWhenVisible(fn, ms) {
  const ref = useRef(fn)
  useEffect(() => { ref.current = fn })
  useEffect(() => {
    const tick = () => { if (document.visibilityState !== 'hidden') ref.current() }
    const id = setInterval(tick, ms)
    return () => clearInterval(id)
  }, [ms])
}

// The app theme ("light" or "dark") from the <html data-theme> attribute.
// Follows changes through a MutationObserver instead of polling.
export function useTheme() {
  const read = () => (document.documentElement.dataset.theme === 'dark' ? 'dark' : 'light')
  const [theme, setTheme] = useState(read)
  useEffect(() => {
    const observer = new MutationObserver(() => setTheme(read()))
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] })
    return () => observer.disconnect()
    // read is a pure function of the DOM and is recreated each render, so it is intentionally left out.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  return theme
}
