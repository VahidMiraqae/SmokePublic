import { useCallback, useEffect, useRef, useState } from 'react'

// Buffers high-frequency log lines and flushes them to state at most every
// `flushMs`. Complete lines are kept in an array with a running size, so a flush
// trims the oldest lines by count instead of re-slicing the whole text.
//
//   const { text, append, replace } = useThrottledLog()
//
// `text` is capped at `maxChars` (oldest content dropped).
// `replace(value)` drops any pending lines and sets the buffer directly
// (used when switching to another log source). It applies the same cap.
export function useThrottledLog({ maxChars = 200000, flushMs = 250 } = {}) {
  const [text, setText] = useState('')
  const linesRef = useRef([])
  const sizeRef = useRef(0) // chars in linesRef, counting one '\n' per line
  const pendingRef = useRef([])
  const timerRef = useRef(null)

  const flush = useCallback(() => {
    timerRef.current = null
    const pending = pendingRef.current
    if (pending.length === 0) return
    pendingRef.current = []
    const lines = linesRef.current
    for (const line of pending) {
      lines.push(line)
      sizeRef.current += line.length + 1
    }
    let drop = 0
    while (sizeRef.current > maxChars && drop < lines.length - 1) {
      sizeRef.current -= lines[drop].length + 1
      drop++
    }
    if (drop) lines.splice(0, drop)
    const out = lines.join('\n') + '\n'
    setText(out.length > maxChars ? out.slice(-maxChars) : out)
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
    const capped = (value || '').slice(-maxChars)
    const lines = capped.split('\n')
    if (lines[lines.length - 1] === '') lines.pop()
    linesRef.current = lines
    sizeRef.current = lines.reduce((n, l) => n + l.length + 1, 0)
    setText(capped)
  }, [maxChars])

  useEffect(
    () => () => {
      if (timerRef.current) clearTimeout(timerRef.current)
      pendingRef.current = []
    },
    [],
  )

  return { text, append, replace }
}
