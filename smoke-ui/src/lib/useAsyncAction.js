import { useCallback, useRef, useState } from 'react'

// Shared busy/try/catch/finally wrapper used by page-level actions.
//
//   const { busy, run } = useAsyncAction(toast)
//   await run(() => serviceApi.start(), { onSuccess: () => toast('Start done.') })
//
// Defaults: a thrown error is reported through `toast(e.message, 'error')`.
// Pass `onError` to handle it yourself, `rethrow: true` to also propagate it,
// and `onSuccess(result)` for the happy path. Concurrent calls are ignored.
export function useAsyncAction(toast) {
  const [busy, setBusy] = useState(false)
  const busyRef = useRef(false)

  const run = useCallback(
    async (fn, options = {}) => {
      if (busyRef.current) return undefined
      const { onSuccess, onError, rethrow = false } = options
      busyRef.current = true
      setBusy(true)
      try {
        const result = await fn()
        if (onSuccess) onSuccess(result)
        return result
      } catch (e) {
        if (onError) onError(e)
        else if (toast) toast(e.message, 'error')
        if (rethrow) throw e
        return undefined
      } finally {
        busyRef.current = false
        setBusy(false)
      }
    },
    [toast],
  )

  return { busy, run }
}
