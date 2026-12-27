import { useEffect, useRef, useState } from 'react'
import Dialog from './Dialog.jsx'
import { setConfirmHandler } from '../lib/confirm.js'

// Shows the questions asked through lib/confirm.js. Mounted once, in main.jsx.
// Cancel has the focus, so Enter on a question nobody read deletes nothing.
export default function ConfirmDialog() {
  const [question, setQuestion] = useState(null)
  const pending = useRef(null)

  useEffect(() => {
    setConfirmHandler((q) => new Promise((resolve) => {
      pending.current?.(false) // a second question replaces the first, which counts as cancelled
      pending.current = resolve
      setQuestion(q)
    }))
    return () => {
      setConfirmHandler(null)
      pending.current?.(false)
      pending.current = null
    }
  }, [])

  if (!question) return null
  const answer = (yes) => {
    const resolve = pending.current
    pending.current = null
    setQuestion(null)
    resolve?.(yes)
  }

  return (
    <Dialog
      title={question.title}
      role="alertdialog"
      className="dialog-confirm"
      onClose={() => answer(false)}
      footer={
        <>
          <button className="btn btn-secondary" data-autofocus onClick={() => answer(false)}>Cancel</button>
          <button className={`btn ${question.danger ? 'btn-danger-solid' : 'btn-primary'}`} onClick={() => answer(true)}>{question.action}</button>
        </>
      }
    >
      {question.body && <p className="dialog-text">{question.body}</p>}
    </Dialog>
  )
}
