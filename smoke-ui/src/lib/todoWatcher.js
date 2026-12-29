import { dataApi } from '../api.js'
import { kvGet, kvReplace } from './serverStore.js'

// The todo list is stored on the Smoke backend under TODOS_KEY. Reminders are fired by the Smoke host
// (TodoReminders.cs), not by the page, so this module only reads and writes the list.
export const TODOS_KEY = 'smoke.todos'
export const TODOS_EVENT = 'smoke-todos-changed'

export function loadTodos() {
  return kvGet(TODOS_KEY, [])
}

function publish(list) {
  kvReplace(TODOS_KEY, list)
  window.dispatchEvent(new Event(TODOS_EVENT))
}

// Re-reads the saved list, which also discards any change that was shown but not saved.
export async function refreshTodos() {
  const { value } = await dataApi.getVersioned(TODOS_KEY)
  publish(Array.isArray(value) ? value : [])
}

// Applies `change` to the saved list. The write carries the version it was based on, so a change saved
// from another window is never overwritten: on a version conflict the list is read again and the change is
// applied again. If the save fails, the list on screen goes back to the saved one and the error is thrown.
export async function mutateTodos(change) {
  publish(change(loadTodos()))
  try {
    for (let attempt = 0; attempt < 5; attempt++) {
      const { value, tag } = await dataApi.getVersioned(TODOS_KEY)
      const next = change(Array.isArray(value) ? value : [])
      try {
        await dataApi.putIfMatch(TODOS_KEY, next, tag)
        publish(next)
        return next
      } catch (e) {
        if (e.status !== 412) throw e
      }
    }
    throw new Error('The todo list kept changing. Try again.')
  } catch (e) {
    await refreshTodos().catch(() => {})
    throw e
  }
}

export const newTodo = (text, due = '') => ({
  id: Math.random().toString(36).slice(2, 10), text: text.trim(), due: due || null, done: false, notified: false,
})

// The next due first, then those without a time.
export const byDue = (a, b) => ((a.due || '9') < (b.due || '9') ? -1 : (a.due || '9') > (b.due || '9') ? 1 : 0)

export const isOverdue = (t, now) => !t.done && !!t.due && new Date(t.due).getTime() < now
