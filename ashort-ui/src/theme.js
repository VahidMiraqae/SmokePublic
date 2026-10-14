// Theme handling: persisted in localStorage, applied via [data-theme] on <html>.

const KEY = 'ashort-theme'

export function getTheme() {
  try {
    return localStorage.getItem(KEY) || 'light'
  } catch {
    return 'light'
  }
}

export function applyTheme(theme) {
  document.documentElement.setAttribute('data-theme', theme)
  try {
    localStorage.setItem(KEY, theme)
  } catch {
    // storage may be unavailable; theme still applies for this session
  }
}

// Applies the stored theme immediately (call before render to avoid a flash).
export function initTheme() {
  applyTheme(getTheme())
}
