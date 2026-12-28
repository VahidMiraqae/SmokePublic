import { useEffect } from 'react'
import { ChevronLeft } from 'lucide-react'
import ResizablePage from './ResizablePage.jsx'
import Info from './Info.jsx'

// The standard page layout.
// One title row: the title, the section switch, and the top-level actions at the right end.
// `subtitle` says what the page is for, behind an (i). `status` is a short live line that stays in view (who is signed in,
// which folder is open).
// `sections` ([{ key, label }]) is optional; `activeSection` and `onSectionChange` control it.
// `nav` is a switch the page draws itself (the open repositories in Git); it takes the free room of the row.
// `actions` is the top-level menu for the current section; pass a different one per section.
// `onBack` puts a way back to the list in front of the title, on a page about one item of it.
// `width` is 'full' (fills the window) or { storageKey, defaultWidth } (the user resizes it with the grip).
// The content goes in `children`. `fill` makes the content take the rest of the window height (for pages with their own scrolling panes).
export default function PageShell({ title, subtitle, status, nav, sections, activeSection, onSectionChange, actions, width = 'full', fill = false, onBack, children }) {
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
          {onBack && <button className="btn btn-ghost btn-sm btn-icon" onClick={onBack} title="Back" aria-label="Back"><ChevronLeft /></button>}
          <h1>{title}</h1>
          <Info>{subtitle}</Info>
          {status && <div className="page-shell-status" title={typeof status === 'string' ? status : undefined}>{status}</div>}
        </div>
        {nav && <div className="page-shell-nav">{nav}</div>}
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
