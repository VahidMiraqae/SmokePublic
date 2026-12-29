import StatusDot from '../../components/StatusDot.jsx'

// A player, a game or a race in a panel: a dot when someone is there, the name, one line about it, and its button.
export function PlayerRow({ online, name, detail, title, children }) {
  return (
    <div className="panel-item">
      <StatusDot running={online} />
      <div className="row-text" title={title}>
        <div>{name}</div>
        {detail && <div className="list-sub">{detail}</div>}
      </div>
      {children}
    </div>
  )
}
