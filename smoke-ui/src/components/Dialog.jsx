import { useEffect, useId, useRef } from 'react'
import { X } from 'lucide-react'
import { askConfirm } from '../lib/confirm.js'

const FOCUSABLE = 'a[href], button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled), [tabindex]:not([tabindex="-1"])'

// The open dialogs, oldest first. Only the newest one reacts to the keyboard, so Esc on a question asked from inside
// a form closes the question and not the form under it.
const stack = []

// The last two focused elements. An autoFocus field takes the focus before the dialog's own effect runs, so the element
// to go back to is the one before it.
let focused = null
let focusedBefore = null
document.addEventListener('focusin', (e) => { focusedBefore = focused; focused = e.target })
const opener = (node) => (node.contains(focused) ? focusedBefore : document.activeElement)

// Modal dialog: header with title + close, body, optional footer. The focus moves in when it opens (to the field with
// autoFocus, else to [data-autofocus]), stays in while it is open, and goes back to where it was when it closes.
// `guard` is for a form: once something was typed, Esc and the x ask before it is thrown away. It may also be a function
// that says whether there is something to lose. The Cancel button in the footer closes without asking.
export default function Dialog({ title, onClose, children, footer, className, role = 'dialog', guard = false }) {
  const box = useRef(null)
  const titleId = useId()
  const typed = useRef(false)
  const requestClose = async () => {
    const dirty = guard && (typed.current || (typeof guard === 'function' && guard()))
    if (dirty && !(await askConfirm('Discard your changes? What you entered here is lost.', { action: 'Discard' }))) return
    onClose?.()
  }
  const close = useRef(requestClose)
  useEffect(() => { close.current = requestClose })

  useEffect(() => {
    const me = {}
    stack.push(me)
    const node = box.current
    const before = opener(node)
    if (!node.contains(document.activeElement)) {
      const first = node.querySelector('[data-autofocus]') ?? node.querySelector('.dialog-body input, .dialog-body textarea, .dialog-body select')
      ;(first ?? node).focus()
    }

    const onKey = (e) => {
      if (stack.at(-1) !== me) return
      if (e.key === 'Escape') { close.current?.(); return }
      if (e.key !== 'Tab') return
      const items = [...node.querySelectorAll(FOCUSABLE)].filter((el) => el.offsetParent !== null)
      if (items.length === 0) { e.preventDefault(); return }
      const inside = node.contains(document.activeElement) && document.activeElement !== node
      const edge = e.shiftKey ? items[0] : items.at(-1)
      if (!inside || document.activeElement === edge) {
        e.preventDefault()
        ;(e.shiftKey ? items.at(-1) : items[0]).focus()
      }
    }
    window.addEventListener('keydown', onKey)
    return () => {
      window.removeEventListener('keydown', onKey)
      stack.splice(stack.indexOf(me), 1)
      if (before?.isConnected) before.focus()
    }
  }, [])

  return (
    // The backdrop does not dismiss the dialog (issue #40): a form filled in and then
    // clicked away from must not lose what was typed. Close is Esc or the X only.
    <div className="dialog-backdrop">
      <div ref={box} className={className ? `dialog ${className}` : 'dialog'} role={role} aria-modal="true" aria-labelledby={titleId}
        tabIndex={-1} onClick={(e) => e.stopPropagation()}>
        <div className="dialog-header">
          <span id={titleId}>{title}</span>
          <button className="btn btn-ghost btn-icon" onClick={requestClose} title="Close" aria-label="Close">
            <X />
          </button>
        </div>
        <div className="dialog-body" onInput={() => { typed.current = true }}>{children}</div>
        {footer && <div className="dialog-footer">{footer}</div>}
      </div>
    </div>
  )
}

