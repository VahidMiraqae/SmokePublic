import { useEffect, useState } from 'react'
import { backends, request } from '../api.js'
import { updatesEnabled } from './feature.js'
import './update.css'

// Update status for the whole app. The Settings link in Layout and the Settings section read the
// same value, so it is loaded once and shared. A build that is updated by hand keeps this off; see feature.js.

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

// The published releases with their notes, for the Updates section in Settings.
export function getReleaseNotes(take = 10) {
  return request(backends.smoke, `/api/update/notes?take=${take}`)
}

// Installing an update restarts Smoke, but this page is still showing the old build. Poll the restarted
// app until it reports the version that was installed, then reload: the user never has to refresh.
// The watcher lives here, not in the page, so moving around Smoke during the restart does not stop it.
let restartTimer = null

export function watchForRestart(version, onStalled) {
  if (restartTimer) clearInterval(restartTimer)
  const stop = () => { clearInterval(restartTimer); restartTimer = null }
  let tries = 0
  restartTimer = setInterval(async () => {
    // Give up after 5 minutes, but say so: a page that silently stops watching leaves the
    // user on the old build with a button that never changes (issue #23).
    if (++tries > 150) { stop(); onStalled?.('Smoke did not come back on its own. Reload this page to continue.'); return }
    try {
      const status = await getUpdate()
      if (status.current === version) {
        stop()
        location.reload()
      }
    } catch {
      // Smoke is still starting; the next try reads it.
    }
  }, 2000)
}

export function useUpdate() {
  const [update, setUpdate] = useState(current)
  useEffect(() => {
    // Off in a build that is updated by hand: nothing is asked and the Settings section stays empty.
    if (!updatesEnabled) return
    listeners.add(setUpdate)
    if (!started) {
      started = true
      getUpdate().then(publish).catch(() => publish({ failed: true }))
    }
    return () => listeners.delete(setUpdate)
  }, [])
  return { update, setUpdate: publish }
}
