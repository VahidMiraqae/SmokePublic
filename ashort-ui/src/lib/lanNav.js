import { useEffect, useState } from 'react'
import { lanApi } from '../api.js'

// Visitors from another PC open the app by the PC's address. They see only the sections the user shared.
const LAN = !['localhost', '127.0.0.1'].includes(window.location.hostname)

let allowedOnce = null
function loadAllowed() {
  allowedOnce ??= lanApi.allowed().then((r) => new Set(r.allowed)).catch(() => new Set())
  return allowedOnce
}

// Set of section keys a LAN visitor may see; null on this PC (everything is shown). Loaded once.
export function useLanNav() {
  const [allowed, setAllowed] = useState(() => (LAN ? new Set() : null))
  useEffect(() => { if (LAN) loadAllowed().then(setAllowed) }, [])
  return allowed
}

// Section key of a nav entry: its route without the leading slash ("/" is "home").
export const sectionKey = (to) => (to === '/' ? 'home' : to.slice(1))

export const isShown = (link, allowed) => !allowed || allowed.has(sectionKey(link.to))
