import ListRow from '../../components/ListRow.jsx'
import StatusDot from '../../components/StatusDot.jsx'

// A player, a game or a race in a list: a dot when someone is there, the name, one line about it, and its button.
export function PlayerRow({ online, name, detail, children }) {
  return (
    <ListRow
      leading={(
        <>
          <StatusDot running={online} />
          <div className="row-text">
            <div className="list-title">{name}</div>
            {detail && <div className="list-sub">{detail}</div>}
          </div>
        </>
      )}
      trailing={children}
    />
  )
}
