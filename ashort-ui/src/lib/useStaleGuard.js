import { useCallback, useEffect, useRef } from 'react'

// Discards responses that are no longer the newest request.
//
//   const guard = useStaleGuard()
//   const token = guard.next()
//   const data = await api.get()
//   if (guard.isStale(token)) return
//   setState(data)
//
// `isStale` also reports true after unmount, so the same check covers
// setState-after-unmount warnings.
export function useStaleGuard() {
  const seq = useRef(0)
  const mounted = useRef(true)

  useEffect(() => {
    mounted.current = true
    return () => { mounted.current = false }
  }, [])

  const next = useCallback(() => ++seq.current, [])
  const isStale = useCallback((token) => !mounted.current || token !== seq.current, [])

  return { next, isStale }
}
