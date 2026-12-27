import { AlertCircle } from 'lucide-react'

// What a page or a list shows when it has nothing to show: a title, one line of help and at most one action.
// `tone="error"` is the same block for something that failed.
export default function EmptyState({ icon: Icon, title, children, action, tone }) {
  const Shown = Icon ?? (tone === 'error' ? AlertCircle : null)
  return (
    <div className={`empty-state${tone ? ` ${tone}` : ''}`} role={tone === 'error' ? 'alert' : undefined}>
      {Shown && <Shown aria-hidden="true" />}
      <div className="empty-state-title">{title}</div>
      {children && <div className="empty-state-text">{children}</div>}
      {action}
    </div>
  )
}
