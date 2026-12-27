import { useEffect } from 'react'
import ResizablePage from './ResizablePage.jsx'

// The standard page layout.
// Title row: title and subtitle on the left, the section switch in the center, the top-level actions on the right.
// `sections` ([{ key, label }]) is optional; `activeSection` and `onSectionChange` control it.
// `actions` is the top-level menu for the current section; pass a different one per section.
// `width` is 'full' (fills the window) or { storageKey, defaultWidth } (the user resizes it with the grip).
// The content goes in `children`. `fill` makes the content take the rest of the window height (for pages with their own scrolling panes).
export default function PageShell({ title, subtitle, sections, activeSection, onSectionChange, actions, width = 'full', fill = false, children }) {
  // The window title names the page, so a browser tab or the taskbar says which one is open.
  useEffect(() => {
    if (typeof title !== 'string') return
    document.title = `${title} - Smoke`
    return () => { document.title = 'Smoke' }
  }, [title])
  const page = (
    <div className={`page-shell${fill ? ' fill' : ''}`}>
      <header className="page-shell-header">
        <div className="page-shell-title">
          <h1>{title}</h1>
          {subtitle && <div className="subtitle">{subtitle}</div>}
        </div>
        {sections && (
          <div className="segmented page-shell-sections" role="tablist">
            {sections.map((s) => (
              <button
                key={s.key}
                role="tab"
                aria-selected={activeSection === s.key}
                className={`segmented-item${activeSection === s.key ? ' active' : ''}`}
                onClick={() => onSectionChange(s.key)}
              >
                {s.label}
              </button>
            ))}
          </div>
        )}
        {actions && <div className="page-shell-actions">{actions}</div>}
      </header>
      <div className="page-shell-content">{children}</div>
    </div>
  )
  if (width === 'full') return page
  return <ResizablePage storageKey={width.storageKey} defaultWidth={width.defaultWidth}>{page}</ResizablePage>
}
