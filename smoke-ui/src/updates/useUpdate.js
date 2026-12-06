import { useEffect, useState } from 'react'
import { backends, request } from '../api.js'
import './update.css'

// Update status for the whole app. The Settings link in Layout and the Settings section read the
// same value, so it is loaded once and shared. Smoke (private) has a stub at this path; the export
// replaces the stub with this file (public-export.txt, [overlay]).

let current = null
let started = false
const listeners = new Set()

function publish(value) {
  current = value
  listeners.forEach((fn) => fn(value))
}

export function getUpdate(force = false) {
  return request(backends.smoke, `/api/update${force ? '?force=true' : ''}`)
}

export function installUpdate() {
  return request(backends.smoke, '/api/update/install', { method: 'POST' })
}

export function useUpdate() {
  const [update, setUpdate] = useState(current)
  useEffect(() => {
    listeners.add(setUpdate)
    if (!started) {
      started = true
      getUpdate().then(publish).catch(() => publish({ failed: true }))
    }
    return () => listeners.delete(setUpdate)
  }, [])
  return { update, setUpdate: publish }
}
