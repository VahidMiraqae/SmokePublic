import { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react'
import { AlertCircle, CheckCircle2, X } from 'lucide-react'

const ToastContext = createContext()
const MAX = 4
// An error is read and acted on, so it stays longer than a confirmation.
const STAY_MS = { success: 3500, error: 9000 }

// Messages stack: a second one does not wipe the first before it was read. The same text shown again only restarts
// its time, so an error that repeats on every poll is one message.
export function ToastProvider({ children }) {
  const [toasts, setToasts] = useState([])
  const timers = useRef(new Map())
  const nextId = useRef(1)

  const dismiss = useCallback((id) => {
    clearTimeout(timers.current.get(id))
    timers.current.delete(id)
    setToasts((all) => all.filter((t) => t.id !== id))
  }, [])

  // `action` is { label, onClick } and keeps the message until it is dismissed.
  const show = useCallback((message, type = 'success', action = null) => {
    const id = nextId.current++
    setToasts((all) => {
      const kept = all.filter((t) => t.message !== message || t.type !== type)
      return [...kept, { id, message, type, action }].slice(-MAX)
    })
    if (!action) timers.current.set(id, setTimeout(() => dismiss(id), STAY_MS[type] ?? STAY_MS.success))
  }, [dismiss])

  useEffect(() => {
    const running = timers.current
    return () => { for (const t of running.values()) clearTimeout(t) }
  }, [])

  // Save problems from the data store arrive as events, because that code runs outside React.
  useEffect(() => {
    const onNotice = (e) => show(e.detail.message, e.detail.type, e.detail.action)
    window.addEventListener('smoke:notice', onNotice)
    return () => window.removeEventListener('smoke:notice', onNotice)
  }, [show])

  return (
    <ToastContext.Provider value={show}>
      {children}
      <div className="toasts" aria-live="polite">
        {toasts.map((t) => (
          <div key={t.id} className={`toast toast-${t.type}`} role={t.type === 'error' ? 'alert' : 'status'}>
            {t.type === 'error' ? <AlertCircle /> : <CheckCircle2 />}
            <span className="toast-text">{t.message}</span>
            {t.action && <button className="toast-action" onClick={() => { dismiss(t.id); t.action.onClick() }}>{t.action.label}</button>}
            <button className="toast-close" title="Dismiss" aria-label="Dismiss" onClick={() => dismiss(t.id)}><X /></button>
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  )
}

export function useToast() {
  return useContext(ToastContext)
}
