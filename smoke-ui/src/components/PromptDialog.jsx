import { createContext, useCallback, useContext, useRef, useState } from 'react'
import Dialog from './Dialog.jsx'
import Field from './Field.jsx'

const PromptContext = createContext(null)

// Asks for one value before a shortcut runs, so every place a shortcut can be
// launched - the Shortcuts page, the top bar, Ctrl+K - asks the same way.
// ask(prompt, title) resolves to the typed text, or null when it is dismissed,
// which is how a cancel is told apart from an empty answer.
// Any other single value is asked for the same way: ask('Name', 'Rename share', { action: 'Rename', initial: name })
// uses the title as it is and names the button.
export function PromptProvider({ children }) {
  const [request, setRequest] = useState(null)
  const [value, setValue] = useState('')
  const pending = useRef(null) // the resolve of the question on screen, if any

  const ask = useCallback((prompt, title, { action = null, initial = '' } = {}) => new Promise((resolve) => {
    // A second question replaces the first. The first caller is told it was cancelled
    // rather than left waiting for an answer that will never come.
    pending.current?.(null)
    setValue(initial)
    pending.current = resolve
    setRequest({ prompt, title, action })
  }), [])

  const finish = (result) => {
    const resolve = pending.current
    pending.current = null
    setRequest(null)
    resolve?.(result)
  }

  return (
    <PromptContext.Provider value={ask}>
      {children}
      {request && (
        <Dialog
          title={request.action ? request.title : request.title ? `Run ${request.title}` : 'Enter a value'}
          onClose={() => finish(null)}
          footer={
            <>
              <button className="btn btn-secondary" onClick={() => finish(null)}>Cancel</button>
              <button className="btn btn-primary" onClick={() => finish(value)}>{request.action ?? 'Run'}</button>
            </>
          }
        >
          <Field label={request.prompt}>
            <input className="input" autoFocus onFocus={(e) => e.target.select()} value={value}
              onChange={(e) => setValue(e.target.value)}
              onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); finish(value) } }} />
          </Field>
        </Dialog>
      )}
    </PromptContext.Provider>
  )
}

// The ask function: (prompt, title) => Promise<string | null>.
export function usePrompt() {
  return useContext(PromptContext)
}