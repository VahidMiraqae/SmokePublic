import { useState, createContext, useContext, useCallback, useEffect, useRef } from 'react'
import { CheckCircle2, AlertCircle } from 'lucide-react'

const ToastContext = createContext()

export function ToastProvider({ children }) {
  const [toast, setToast] = useState(null)
  const timerRef = useRef(null)

  const clear = useCallback(() => {
    if (timerRef.current) {
      clearTimeout(timerRef.current)
      timerRef.current = null
    }
  }, [])

  const show = useCallback(
    (message, type = 'success') => {
      // Restart the dismissal timer so a new toast is not killed early by the
      // previous toast's timer.
      clear()
      setToast({ message, type })
      timerRef.current = setTimeout(() => {
        timerRef.current = null
        setToast(null)
      }, 3500)
    },
    [clear],
  )

  useEffect(() => clear, [clear])

  // Save problems from the data store arrive as events, because that code runs outside React.
  useEffect(() => {
    const onNotice = (e) => show(e.detail.message, e.detail.type)
    window.addEventListener('ashort:notice', onNotice)
    return () => window.removeEventListener('ashort:notice', onNotice)
  }, [show])

  return (
    <ToastContext.Provider value={show}>
      {children}
      {toast && (
        <div className={`toast toast-${toast.type}`}>
          {toast.type === 'error' ? <AlertCircle /> : <CheckCircle2 />}
          {toast.message}
        </div>
      )}
    </ToastContext.Provider>
  )
}

export function useToast() {
  return useContext(ToastContext)
}
