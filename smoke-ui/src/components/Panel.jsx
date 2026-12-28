import Info from './Info.jsx'

// One topic on a page: a titled block with its own actions. Panels sit in `.panels`, which puts them side by side as
// far as the width goes. `info` explains the topic, behind an (i).
export default function Panel({ title, info, actions, children }) {
  return (
    <section className="panel">
      <header className="panel-head">
        <h2>{title}</h2>
        <Info>{info}</Info>
        {actions && <div className="panel-actions">{actions}</div>}
      </header>
      {children}
    </section>
  )
}

// One line in a panel: what it is on the left, its control on the right.
export function PanelRow({ label, info, children }) {
  return (
    <div className="panel-row">
      <span className="panel-row-label">{label}<Info>{info}</Info></span>
      <span className="panel-row-control">{children}</span>
    </div>
  )
}
