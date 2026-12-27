// Asks the user before something is lost: `if (!(await askConfirm('Delete "x"? This cannot be undone.', { action: 'Delete' }))) return`.
// The text up to the first question mark is the title, the rest explains the consequence. `action` names the button, so
// it says what happens instead of "OK". `danger: false` is for a question that deletes nothing.
// components/ConfirmDialog.jsx registers the handler that shows it. It is a function rather than a hook so code outside
// a component can ask too.
let handler = null

export function setConfirmHandler(fn) {
  handler = fn
}

export function splitQuestion(message) {
  const text = String(message).trim()
  // A question mark inside a quoted name ("What now?") does not end the title.
  let quoted = false
  for (let i = 0; i < text.length; i++) {
    if (text[i] === '"') quoted = !quoted
    if (text[i] === '?' && !quoted) return { title: text.slice(0, i + 1), body: text.slice(i + 1).trim() }
  }
  return { title: text, body: '' }
}

// Resolves true only when the user presses the action button. Without a dialog to show, nothing is confirmed.
export function askConfirm(message, { action = 'Continue', danger = true } = {}) {
  if (!handler) return Promise.resolve(false)
  return handler({ ...splitQuestion(message), action, danger })
}
