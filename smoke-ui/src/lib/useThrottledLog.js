import { useCallback, useEffect, useRef, useState } from 'react'

// Buffers high-frequency log lines and flushes them to state at most every
// `flushMs`. Lines are accumulated in an array and joined only on flush, so
// appending is O(1) per line instead of re-copying the whole buffer.
//
//   const { text, append, replace } = useThrottledLog()
//
// `text` is capped at `maxChars` (oldest content dropped).
// `replace(value)` drops any pending lines and sets the buffer directly
// (used when switching to another log source).
export function useThrottledLog({ maxChars = 200000, flushMs = 100 } = {}) {
  const [text, setText] = useState('')
  const bufferRef = useRef('')
  const pendingRef = useRef([])
  const timerRef = useRef(null)

  const flush = useCallback(() => {
    timerRef.current = null
    const pending = pendingRef.current
    pendingRef.current = []
    if (pending.length === 0) return
    const next = (bufferRef.current + pending.join('\n') + '\n').slice(-maxChars)
    bufferRef.current = next
    setText(next)
  }, [maxChars])

  const append = useCallback(
    (line) => {
      pendingRef.current.push(line)
      if (timerRef.current) return
      timerRef.current = setTimeout(flush, flushMs)
    },
    [flush, flushMs],
  )

  const replace = useCallback((value) => {
    if (timerRef.current) {
      clearTimeout(timerRef.current)
      timerRef.current = null
    }
    pendingRef.current = []
    bufferRef.current = value || ''
    setText(bufferRef.current)
  }, [])

  useEffect(
    () => () => {
      if (timerRef.current) clearTimeout(timerRef.current)
      pendingRef.current = []
    },
    [],
  )

  return { text, append, replace }
}
