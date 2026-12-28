import { useMemo } from 'react'
import { ArrowDown, ArrowUp, Plus, X } from 'lucide-react'
import { fmtDate, fmtRange, fmtSince } from '../../lib/dateFmt.js'

// What the list of rotations and the page of one rotation share.

// Who holds the turn, and since or until when.
export function TurnNow({ rotation: r, nameOf }) {
  if (!r.holderId) return <div className="text-secondary">Nobody yet</div>
  const when = r.mode !== 'schedule' ? fmtSince(r.since) : r.notStarted ? `starts ${fmtDate(r.since)}` : fmtRange(r.since, r.until)
  return (
    <div className="turn-now">
      <strong>{nameOf(r.holderId)}</strong>
      <span className="text-secondary">{r.paused ? 'Paused' : when}</span>
      {!r.paused && !r.done && r.overdue && <span className="text-danger">Overdue</span>}
      {!r.paused && r.done && <span className="text-success">Done</span>}
    </div>
  )
}

// The people in order, with the current one marked and, for a schedule, the next date under each name.
export function SeqStrip({ rotation, nameOf }) {
  const datesFor = useMemo(() => {
    const map = {}
    for (const u of rotation.nextUp || []) {
      if (u.start && !map[u.personId]) map[u.personId] = fmtDate(u.start)
    }
    return map
  }, [rotation.nextUp])

  return (
    <div className="seq-strip">
      {rotation.people.map((pid, i) => (
        <div key={`${pid}-${i}`} className={`seq-item${i === rotation.currentIndex ? ' current' : ''}`}>
          {nameOf(pid)}
          {datesFor[pid] && <span className="seq-date">{datesFor[pid]}</span>}
        </div>
      ))}
    </div>
  )
}

// The people of a rotation, in order. `value` is { people, firstIndex }: the person who goes first stays the same one
// when the order changes.
export function PeopleOrder({ people, value, onChange }) {
  const { people: chosen, firstIndex } = value
  const nameOf = (id) => people.find((p) => p.id === id)?.name ?? id
  // With the first person removed, the turn starts with whoever is now at the top.
  const keepFirst = (next) => onChange({ people: next, firstIndex: Math.max(0, next.indexOf(chosen[firstIndex])) })
  const move = (i, delta) => {
    const next = [...chosen]
    ;[next[i], next[i + delta]] = [next[i + delta], next[i]]
    keepFirst(next)
  }
  return (
    <div>
      {chosen.map((id, i) => (
        <div key={`${id}-${i}`} className="chip-row">
          <span className="chip-index">{i + 1}</span>
          <span className="chip-name">{nameOf(id)}</span>
          <span className="chip-actions">
            <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={() => move(i, -1)} disabled={i === 0} title="Move up"><ArrowUp /></button>
            <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={() => move(i, 1)} disabled={i === chosen.length - 1} title="Move down"><ArrowDown /></button>
            <button type="button" className="btn btn-ghost btn-icon btn-sm" onClick={() => keepFirst(chosen.filter((_, j) => j !== i))} title="Remove"><X /></button>
          </span>
        </div>
      ))}
      <div className="chips mt-8">
        {people.map((p) => (
          <button key={p.id} type="button" className="chip" onClick={() => onChange({ people: [...chosen, p.id], firstIndex })}><Plus /> {p.name}</button>
        ))}
      </div>
    </div>
  )
}

// Who has the first turn or slot.
export function FirstPerson({ people, value, onChange, id }) {
  return (
    <select id={id} value={value.firstIndex} onChange={(e) => onChange({ ...value, firstIndex: Number(e.target.value) })} disabled={value.people.length === 0}>
      {value.people.map((pid, i) => <option key={`${pid}-${i}`} value={i}>{people.find((p) => p.id === pid)?.name ?? pid}</option>)}
    </select>
  )
}

export const PEOPLE_HINT = 'Add the same person twice to give them two slots in the cycle.'
