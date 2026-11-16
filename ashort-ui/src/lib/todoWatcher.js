import { ashortApi } from '../api.js'
import { kvGet, kvSet } from './serverStore.js'

// Todos are stored on the AShort backend; this watcher (imported by Layout) fires a toast
// once when an open todo with a reminder time becomes due.
export const TODOS_KEY = 'ashort.todos'
export const TODOS_EVENT = 'ashort-todos-changed'

export function loadTodos() {
  return kvGet(TODOS_KEY, [])
}

export function saveTodos(list) {
  kvSet(TODOS_KEY, list)
  window.dispatchEvent(new Event(TODOS_EVENT))
}

function check() {
  const now = Date.now()
  const list = loadTodos()
  const due = list.filter((t) => !t.done && !t.notified && t.due && new Date(t.due).getTime() <= now)
  if (due.length === 0) return
  saveTodos(list.map((t) => (due.includes(t) ? { ...t, notified: true } : t)))
  due.forEach((t) => ashortApi.showToast('Todo due', t.text).catch(() => {}))
}

if (!window.__ashortTodoWatcher) {
  window.__ashortTodoWatcher = setInterval(check, 15000)
  setTimeout(check, 2000)
}
