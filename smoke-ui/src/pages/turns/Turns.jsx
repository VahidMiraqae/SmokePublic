import { useCallback, useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Plus, X, Check, SkipForward, ArrowUp, ArrowDown, Pause } from 'lucide-react'
import { turnsApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import { useAsyncAction } from '../../lib/useAsyncAction.js'
import Loading from '../../components/Loading.jsx'
import PageShell from '../../components/PageShell.jsx'
import ListRow from '../../components/ListRow.jsx'
import ItemMenu from '../../components/ItemMenu.jsx'
import { fmtDate, fmtRange, fmtSince, todayInputValue } from '../../lib/dateFmt.js'

// ---------------------------------------------------------------------------
// New-rotation inline panel. Not a modal: it slides into the top of the list.
// ---------------------------------------------------------------------------
function NewRotationPanel({ people, onCancel, onCreated }) {
  const [form, setForm] = useState({
    name: '',
    mode: 'schedule',
    people: [],
    firstIndex: 0,
    startDate: todayInputValue(),
    intervalDays: 1,
  })
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  const nameOf = (id) => people.find((p) => p.id === id)?.name ?? id
  const valid = form.name.trim().length > 0 && form.people.length > 0
  const firstIndex = Math.min(form.firstIndex, Math.max(0, form.people.length - 1))

  function addPerson(id) {
    setForm((f) => ({ ...f, people: [...f.people, id] }))
  }

  function removeAt(i) {
    setForm((f) => {
      const first = f.people[f.firstIndex]
      const next = f.people.filter((_, j) => j !== i)
      return { ...f, people: next, firstIndex: next.indexOf(first) }
    })
  }

  function move(i, delta) {
    setForm((f) => {
      const j = i + delta
      if (j < 0 || j >= f.people.length) return f
      const next = [...f.people]
      ;[next[i], next[j]] = [next[j], next[i]]
      const first = f.people[f.firstIndex]
      return { ...f, people: next, firstIndex: next.indexOf(first) }
    })
  }

  async function create() {
    if (!valid) return
    await run(() =>
      turnsApi.createRotation({
        name: form.name,
        mode: form.mode,
        people: form.people,
        firstIndex,
        anchorDate: form.mode === 'schedule' ? `${form.startDate}T00:00:00` : null,
        intervalDays: form.mode === 'schedule' ? Number(form.intervalDays) || 1 : 1,
        skipWeekends: false,
        carryOver: false,
        notify: false,
        overdueAfterDays: 2,
      }),
      { onSuccess: (data) => onCreated(data.state) },
    )
  }

  return (
    <div className="section new-rotation">
      <h2 className="section-title">New rotation</h2>

      <div className="field">
        <label>Name</label>
        <input
          value={form.name}
          onChange={(e) => setForm((f) => ({ ...f, name: e.target.value }))}
          placeholder="e.g. Dishes"
          autoFocus
        />
      </div>

      <div className="field">
        <label>Mode</label>
        <div className="segmented">
          <button
            type="button"
            className={`segmented-item${form.mode === 'schedule' ? ' active' : ''}`}
            onClick={() => setForm((f) => ({ ...f, mode: 'schedule' }))}
          >
            Schedule
          </button>
          <button
            type="button"
            className={`segmented-item${form.mode === 'queue' ? ' active' : ''}`}
            onClick={() => setForm((f) => ({ ...f, mode: 'queue' }))}
          >
            Queue
          </button>
        </div>
        <div className="hint">
          {form.mode === 'schedule'
            ? 'The turn is a calendar slot — it advances on its own.'
            : 'One person holds the turn until someone marks it done.'}
        </div>
      </div>

      <div className="field">
        <label>People, in order</label>
        {form.people.length === 0 && (
          <div className="hint">Pick people below — click again to add the same person for a double slot.</div>
        )}
        {form.people.map((id, i) => (
          <div key={`${id}-${i}`} className="chip-row">
            <span className="chip-index">{i + 1}</span>
            <span className="chip-name">{nameOf(id)}</span>
            <span className="chip-actions">
              <button className="btn btn-ghost btn-icon btn-sm" onClick={() => move(i, -1)} disabled={i === 0} title="Move up">
                <ArrowUp />
              </button>
              <button
                className="btn btn-ghost btn-icon btn-sm"
                onClick={() => move(i, 1)}
                disabled={i === form.people.length - 1}
                title="Move down"
              >
                <ArrowDown />
              </button>
              <button className="btn btn-ghost btn-icon btn-sm" onClick={() => removeAt(i)} title="Remove">
                <X />
              </button>
            </span>
          </div>
        ))}
        {people.length > 0 ? (
          <div className="flex gap-6 wrap mt-8">
            {people.map((p) => (
              <button key={p.id} type="button" className="btn btn-secondary btn-sm" onClick={() => addPerson(p.id)}>
                <Plus /> {p.name}
              </button>
            ))}
          </div>
        ) : (
          <div className="hint">No people yet — add some in the People section below.</div>
        )}
      </div>

      <div className="grid-2">
        <div className="field">
          <label>{form.mode === 'queue' ? 'First turn' : 'First slot'}</label>
          <select
            value={firstIndex}
            onChange={(e) => setForm((f) => ({ ...f, firstIndex: Number(e.target.value) }))}
            disabled={form.people.length === 0}
          >
            {form.people.map((id, i) => (
              <option key={`${id}-${i}`} value={i}>
                {nameOf(id)}
              </option>
            ))}
          </select>
        </div>
        {form.mode === 'schedule' && (
          <>
            <div className="field">
              <label>Start date</label>
              <input type="date" value={form.startDate} onChange={(e) => setForm((f) => ({ ...f, startDate: e.target.value }))} />
            </div>
            <div className="field">
              <label>Slot length (days)</label>
              <input
                type="number"
                min="1"
                value={form.intervalDays}
                onChange={(e) => setForm((f) => ({ ...f, intervalDays: e.target.value }))}
              />
            </div>
          </>
        )}
      </div>

      <div className="flex gap-6 mt-8">
        <button className="btn btn-primary" onClick={create} disabled={!valid || busy}>
          Create rotation
        </button>
        <button className="btn btn-ghost" onClick={onCancel}>
          Cancel
        </button>
      </div>
    </div>
  )
}

// ---------------------------------------------------------------------------

export default function Turns() {
  const [state, setState] = useState(null)
  const [loadError, setLoadError] = useState(null)
  const [showNew, setShowNew] = useState(false)
  const [personName, setPersonName] = useState('')
  const toast = useToast()
  const navigate = useNavigate()
  const { busy, run } = useAsyncAction(toast)

  const refresh = useCallback(async () => {
    try {
      const data = await turnsApi.getState()
      setState(data.state)
      setLoadError(null)
    } catch (e) {
      setLoadError(e.message)
    }
  }, [])

  useEffect(() => {
    refresh()
  }, [refresh])

  if (!state) {
    return loadError ? <p className="text-secondary">{loadError}</p> : <Loading label="turns" />
  }

  const people = state.people
  const nameOf = (id) => people.find((p) => p.id === id)?.name ?? id

  function statusText(r) {
    if (!r.holderId) return null
    const holder = nameOf(r.holderId)
    if (r.paused) return <span className="text-secondary">Paused — {holder}</span>
    const overdue = r.overdue && (
      <span className="text-danger"> · overdue</span>
    )
    if (r.mode === 'schedule') {
      if (r.notStarted) return <span>Starts {fmtDate(r.since)} — {holder}</span>
      return (
        <span>
          {holder} · {fmtRange(r.since, r.until)}
          {r.done ? <span className="text-secondary"> · done</span> : overdue}
        </span>
      )
    }
    return (
      <span>
        Now: {holder} <span className="text-secondary">{fmtSince(r.since)}</span>
        {overdue}
      </span>
    )
  }

  async function quickAction(r, action, note) {
    const api = action === 'done' ? turnsApi.done : turnsApi.skip
    const ok = await run(() => api(r.id, note), { onSuccess: (data) => setState(data.state) })
    if (ok) toast(`${nameOf(r.holderId)}'s turn ${action === 'done' ? 'marked done' : 'skipped'}.`)
  }

  async function addPerson() {
    const name = personName.trim()
    if (!name) return
    const ok = await run(() => turnsApi.addPerson(name), {
      onSuccess: (data) => {
        setState(data.state)
        setPersonName('')
      },
    })
    if (ok) toast(`Added ${name}.`)
  }

  // A move to another workspace takes the person out through the same call once the copy has landed. One used in a
  // rotation cannot be taken out at all: the backend refuses it, and says which rotations hold it.
  async function deletePerson(p) {
    await run(() => turnsApi.deletePerson(p.id), {
      onSuccess: (data) => setState(data.state),
      onError: (e) => toast(e.message, 'error'),
    })
  }

  return (
    <div>
      <PageShell
        title="Turns"
        subtitle="Who's up next — rotations by calendar or by completion."
        actions={
          <button className="btn btn-primary" onClick={() => setShowNew((v) => !v)}>
            <Plus /> New rotation
          </button>
        }
      >

      {showNew && (
        <NewRotationPanel
          people={people}
          onCancel={() => setShowNew(false)}
          onCreated={(s) => {
            setState(s)
            setShowNew(false)
            toast('Rotation created.')
          }}
        />
      )}

      {state.rotations.length === 0 && !showNew ? (
        <div className="section">
          <p className="text-secondary">No rotations yet. Create one to start tracking turns.</p>
        </div>
      ) : (
        state.rotations.length > 0 && (
          <div className="section">
            <h2 className="section-title">Rotations</h2>
            <div className="list">
              {state.rotations.map((r) => (
                <ListRow
                  key={r.id}
                  onClick={() => navigate(`/turns/${r.id}`)}
                  inactive={r.paused}
                  leading={
                    <div>
                      <div className="list-title">
                        {r.name}
                        <span className="text-secondary mode-label">
                          {r.mode === 'schedule' ? 'Schedule' : 'Queue'}
                        </span>
                      </div>
                      <div className="list-sub">{statusText(r)}</div>
                    </div>
                  }
                  actions={
                    r.paused ? (
                      <span className="text-secondary">
                        <Pause /> paused
                      </span>
                    ) : (
                      <>
                        <button
                          className={`btn btn-icon btn-sm${r.mode === 'queue' ? ' btn-primary' : ' btn-ghost'}`}
                          disabled={r.mode === 'schedule' && r.done}
                          title="Mark done"
                          onClick={() => quickAction(r, 'done')}
                        >
                          <Check />
                        </button>
                        {r.mode === 'queue' && (
                          <button
                            className="btn btn-ghost btn-icon btn-sm"
                            title="Skip turn"
                            onClick={() => quickAction(r, 'skip')}
                          >
                            <SkipForward />
                          </button>
                        )}
                      </>
                    )
                  }
                />
              ))}
            </div>
          </div>
        )
      )}

      <div className="section">
        <h2 className="section-title">People</h2>
        <div className="list">
          {people.length === 0 && (
            <div className="list-row">
              <span className="text-secondary">No people yet.</span>
            </div>
          )}
          {people.map((p) => (
            <ListRow
              key={p.id}
              leading={<span>{p.name}</span>}
              trailing={
                p.usedIn.length > 0 && (
                  <span className="text-secondary hint-text">used in {p.usedIn.join(', ')}</span>
                )
              }
              actions={<ItemMenu item={{ kind: 'turnPerson', id: p.id, title: p.name }} canMove={p.usedIn.length === 0} onDelete={() => deletePerson(p)} />}
            />
          ))}
        </div>
        <div className="flex gap-6 mt-8 add-person-row">
          <input
            value={personName}
            onChange={(e) => setPersonName(e.target.value)}
            placeholder="Add a person…"
            onKeyDown={(e) => e.key === 'Enter' && addPerson()}
          />
          <button className="btn btn-secondary" onClick={addPerson} disabled={!personName.trim() || busy}>
            <Plus /> Add
          </button>
        </div>
      </div>
      </PageShell>
    </div>
  )
}
