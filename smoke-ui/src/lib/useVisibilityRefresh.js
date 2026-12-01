import { useEffect, useRef } from 'react'

// Refreshes a page when the user comes back to it, and optionally on a timer.
//
//   useVisibilityRefresh(refresh, { ms: 5000 })
//   useVisibilityRefresh(reconcile, { ms: autoMinutes ? 15000 : 0, tick: staleOnly, focus: false })
//
// `wake` runs on window focus (unless focus is false) and when the page becomes visible.
// `tick` runs every `ms` milliseconds; it defaults to `wake`. Pass ms 0 for no timer.
// Every trigger is skipped while the page is hidden. One window return fires both focus and
// visibilitychange, so wakes closer than WAKE_DEDUPE_MS together run once. The callbacks are
// read through refs, so inline functions do not re-attach listeners or restart the timer on each render.
const WAKE_DEDUPE_MS = 500

export function useVisibilityRefresh(wake, { ms = 0, tick, focus = true } = {}) {
  const wakeRef = useRef(wake)
  const tickRef = useRef(tick ?? wake)
  useEffect(() => {
    wakeRef.current = wake
    tickRef.current = tick ?? wake
  })

  useEffect(() => {
    const visible = () => document.visibilityState !== 'hidden'
    let lastWake = 0
    const onWake = () => {
      if (!visible()) return
      const nowMs = Date.now()
      if (nowMs - lastWake < WAKE_DEDUPE_MS) return
      lastWake = nowMs
      wakeRef.current()
    }
    const onTick = () => { if (visible()) tickRef.current() }
    if (focus) window.addEventListener('focus', onWake)
    document.addEventListener('visibilitychange', onWake)
    const id = ms ? setInterval(onTick, ms) : null
    return () => {
      if (focus) window.removeEventListener('focus', onWake)
      document.removeEventListener('visibilitychange', onWake)
      if (id) clearInterval(id)
    }
  }, [ms, focus])
}
