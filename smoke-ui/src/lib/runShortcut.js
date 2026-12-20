import { useCallback } from 'react'
import { shortcutsApi } from '../api.js'
import { usePrompt } from '../components/PromptDialog.jsx'
import { useToast } from '../components/Toast.jsx'

// Launches a shortcut from one place, so the Shortcuts page, the top bar and Ctrl+K
// all behave the same: a shortcut that asks a question asks first, and the typed
// text goes to the backend, which puts it where {input} sits in the command.
export function useShortcutRun() {
  const ask = usePrompt()
  const toast = useToast()

  // Resolves to true when the shortcut was launched, so a caller that blocks a
  // second launch while one is in flight knows when to unblock.
  return useCallback(async (s) => {
    if (s.prompt) {
      const input = await ask(s.prompt, s.name)
      if (input === null) return false
      try {
        await shortcutsApi.run(s.id, input)
        return true
      } catch (e) {
        toast(e.message, 'error')
        return false
      }
    }
    try {
      await shortcutsApi.run(s.id)
      return true
    } catch (e) {
      toast(e.message, 'error')
      return false
    }
  }, [ask, toast])
}