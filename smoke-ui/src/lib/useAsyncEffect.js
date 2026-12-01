import { useEffect } from 'react'

// Runs an async load when the deps change. `load` receives an isLive() check; once the deps change
// or the component unmounts, isLive() returns false, so a superseded load can skip its state updates.
//
//   useAsyncEffect(async (isLive) => { const s = await api.get(); if (isLive()) setS(s) }, [id])
export function useAsyncEffect(load, deps) {
  useEffect(() => {
    let live = true
    load(() => live)
    return () => { live = false }
    // The caller owns the deps list, the same as useEffect.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, deps)
}
