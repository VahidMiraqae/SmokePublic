import { useEffect, useState } from 'react'

// Returns `value` after it has stopped changing for `delay` ms.
// Use for search boxes / filter inputs that trigger requests on change.
export function useDebouncedValue(value, delay = 300) {
  const [debounced, setDebounced] = useState(value)

  useEffect(() => {
    const id = setTimeout(() => setDebounced(value), delay)
    return () => clearTimeout(id)
  }, [value, delay])

  return debounced
}
