// One-time move of browser settings from the old AShort name: copies each "ashort.X" (and "ashort-X") localStorage key
// to "smoke.X" (or "smoke-X") when the new key is absent, then removes the old key. Runs before any module reads storage.
try {
  const OLD = /^ashort([.-])/
  const oldKeys = []
  for (let i = 0; i < localStorage.length; i++) {
    const key = localStorage.key(i)
    if (key && OLD.test(key)) oldKeys.push(key)
  }
  for (const oldKey of oldKeys) {
    const newKey = oldKey.replace(OLD, 'smoke$1')
    if (localStorage.getItem(newKey) === null) {
      localStorage.setItem(newKey, localStorage.getItem(oldKey))
    }
    localStorage.removeItem(oldKey)
  }
} catch {
  // Storage can be unavailable; there is nothing to move then.
}
