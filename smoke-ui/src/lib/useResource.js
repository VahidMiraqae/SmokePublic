import { useCallback, useEffect, useRef, useState } from 'react'

// Data a page loads when it opens: const { data, setData, error, reload } = useResource(() => trashApi.list().then((r) => r.items))
// `data` is null until the first load succeeds. After that a failed reload keeps the data on screen and only sets
// `error`. An answer that arrives after a newer request, or after setData, is dropped.
export function useResource(load) {
  const [data, setState] = useState(null)
  const [error, setError] = useState('')
  const latest = useRef(0)
  const loadRef = useRef(load)
  useEffect(() => { loadRef.current = load })

  const reload = useCallback(async () => {
    const id = ++latest.current
    try {
      const value = await loadRef.current()
      if (id !== latest.current) return
      setState(value)
      setError('')
    } catch (e) {
      if (id === latest.current) setError(e.message || 'Smoke is not responding.')
    }
  }, [])

  const setData = useCallback((value) => {
    latest.current++
    setError('')
    setState(value)
  }, [])

  useEffect(() => {
    reload()
    return () => { latest.current++ }
  }, [reload])

  return { data, setData, error, reload }
}
