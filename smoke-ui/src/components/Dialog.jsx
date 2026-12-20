import { useEffect } from 'react'
import { X } from 'lucide-react'

// Minimal modal dialog: header with title + close, body, optional footer.
export default function Dialog({ title, onClose, children, footer, className }) {
  // Esc closes the dialog.
  useEffect(() => {
    const onKey = (e) => { if (e.key === 'Escape') onClose?.() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose])
  return (
    // The backdrop does not dismiss the dialog (issue #40): a form filled in and then
    // clicked away from must not lose what was typed. Close is Esc or the X only.
    <div className="dialog-backdrop">
      <div className={className ? `dialog ${className}` : 'dialog'} role="dialog" aria-modal="true" onClick={(e) => e.stopPropagation()}>
        <div className="dialog-header">
          <span>{title}</span>
          <button className="btn btn-ghost btn-icon" onClick={onClose} title="Close">
            <X />
          </button>
        </div>
        <div className="dialog-body">{children}</div>
        {footer && <div className="dialog-footer">{footer}</div>}
      </div>
    </div>
  )
}
