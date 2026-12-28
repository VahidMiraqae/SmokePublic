import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { Check, Plus, Repeat, SkipForward } from 'lucide-react'
import { turnsApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import { useAsyncAction } from '../../lib/useAsyncAction.js'
import { useResource } from '../../lib/useResource.js'
import { askConfirm } from '../../lib/confirm.js'
import { todayInputValue } from '../../lib/dateFmt.js'
import PageShell from '../../components/PageShell.jsx'
import PagePending from '../../components/PagePending.jsx'
import Panel from '../../components/Panel.jsx'
import Dialog from '../../components/Dialog.jsx'
import EmptyState from '../../components/EmptyState.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import Field from '../../components/Field.jsx'
import ItemMenu from '../../components/ItemMenu.jsx'
import Segmented from '../../components/Segmented.jsx'
import { FirstPerson, PEOPLE_HINT, PeopleOrder, SeqStrip, TurnNow } from './parts.jsx'

const MODES = [{ value: 'schedule', label: 'Schedule' }, { value: 'queue', label: 'Queue' }]
const MODE_HINT = {
  schedule: 'The turn is a calendar slot. It advances on its own.',
  queue: 'One person holds the turn until someone marks it done.',
}

function NewRotationDialog({ people, onClose, onCreated }) {
  const [form, setForm] = useState({ name: '', mode: 'schedule', startDate: todayInputValue(), intervalDays: 1 })
  const [order, setOrder] = useState({ people: [], firstIndex: 0 })
  const { busy, run } = useAsyncAction(useToast())
  const set = (patch) => setForm((f) => ({ ...f, ...patch }))
  const schedule = form.mode === 'schedule'
  const valid = form.name.trim().length > 0 && order.people.length > 0

  const create = () => run(() => turnsApi.createRotation({
    name: form.name,
    mode: form.mode,
    people: order.people,
    firstIndex: order.firstIndex,
    anchorDate: schedule ? `${form.startDate}T00:00:00` : null,
    intervalDays: schedule ? Number(form.intervalDays) || 1 : 1,
    skipWeekends: false,
    carryOver: false,
    notify: false,
    overdueAfterDays: 2,
  }), { onSuccess: (data) => onCreated(data.state) })

  return (
    <Dialog title="New rotation" onClose={onClose} guard={() => order.people.length > 0}
      footer={
        <>
          <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
          <button className="btn btn-primary" onClick={create} disabled={!valid || busy}>Create</button>
        </>
      }>
      <Field label="Name"><input value={form.name} onChange={(e) => set({ name: e.target.value })} placeholder="e.g. Dishes" autoFocus /></Field>
      <Field label="Turns go by" note={MODE_HINT[form.mode]}><Segmented label="Turns go by" options={MODES} value={form.mode} onChange={(mode) => set({ mode })} /></Field>
      <div className="field">
        <div className="field-head"><label>People, in order</label></div>
        {people.length > 0
          ? <PeopleOrder people={people} value={order} onChange={setOrder} />
          : <div className="hint">Nobody to pick yet. Add people on the page first.</div>}
        {people.length > 0 && <div className="hint mt-8">{PEOPLE_HINT}</div>}
      </div>
      <div className="form-grid">
        <Field label={schedule ? 'First slot' : 'First turn'}><FirstPerson people={people} value={order} onChange={setOrder} /></Field>
        {schedule && (
          <>
            <Field label="Start date"><input type="date" value={form.startDate} onChange={(e) => set({ startDate: e.target.value })} /></Field>
            <Field label="Slot length (days)"><input type="number" min="1" value={form.intervalDays} onChange={(e) => set({ intervalDays: e.target.value })} /></Field>
          </>
        )}
      </div>
    </Dialog>
  )
}

export default function Turns() {
  const { data: state, setData: setState, error, reload } = useResource(() => turnsApi.getState().then((r) => r.state))
  const [creating, setCreating] = useState(false)
  const [personName, setPersonName] = useState('')
  const toast = useToast()
  const navigate = useNavigate()
  const { busy, run } = useAsyncAction(toast)

  if (!state) return <PagePending title="Turns" label="the rotations" error={error} onRetry={reload} />

  const people = state.people
  const nameOf = (id) => people.find((p) => p.id === id)?.name ?? id

  async function quickAction(r, action) {
    const api = action === 'done' ? turnsApi.done : turnsApi.skip
    const ok = await run(() => api(r.id), { onSuccess: (data) => setState(data.state) })
    if (ok) toast(`${nameOf(r.holderId)}'s turn ${action === 'done' ? 'marked done' : 'skipped'}.`)
  }

  const setPaused = (r) => run(() => (r.paused ? turnsApi.resume : turnsApi.pause)(r.id), { onSuccess: (data) => setState(data.state) })

  // A move to another workspace takes the rotation out once the copy has landed, so it does not ask again.
  async function deleteRotation(r, viaMove) {
    if (!viaMove && !(await askConfirm(`Delete rotation "${r.name}"? Its history goes with it.`, { action: 'Delete rotation' }))) return
    await run(() => turnsApi.deleteRotation(r.id), { onSuccess: reload })
  }

  async function addPerson() {
    const name = personName.trim()
    if (!name) return
    await run(() => turnsApi.addPerson(name), { onSuccess: (data) => { setState(data.state); setPersonName('') } })
  }

  // A move to another workspace takes the person out through the same call once the copy has landed. One used in a
  // rotation cannot be taken out at all: the backend refuses it, and says which rotations hold it.
  const deletePerson = (p) => run(() => turnsApi.deletePerson(p.id), { onSuccess: (data) => setState(data.state) })

  return (
    <PageShell
      title="Turns"
      subtitle="Who is up next: rotations by calendar or by completion."
      actions={<button className="btn btn-primary" onClick={() => setCreating(true)}><Plus /> New rotation</button>}
    >
      <ErrorText message={error} className="mb-8" onRetry={reload} />
      <div className="board">
        {state.rotations.length === 0 && (
          <Panel title="Rotations"><EmptyState icon={Repeat} title="No rotations yet" /></Panel>
        )}
        {state.rotations.map((r) => (
          <section key={r.id} data-item className={`panel${r.paused ? ' paused' : ''}`}>
            <header className="panel-head">
              <h2><Link to={`/turns/${r.id}`}>{r.name}</Link></h2>
              <span className="tag" title={MODE_HINT[r.mode]}>{r.mode === 'schedule' ? 'Schedule' : 'Queue'}</span>
              <div className="panel-actions">
                <ItemMenu item={{ kind: 'turnRotation', id: r.id, title: r.name }} canMove={!busy}
                  extra={[{ label: 'Open', onClick: () => navigate(`/turns/${r.id}`) }, { label: r.paused ? 'Resume' : 'Pause', onClick: () => setPaused(r) }]}
                  onDelete={({ viaMove } = {}) => deleteRotation(r, viaMove)} />
              </div>
            </header>
            <TurnNow rotation={r} nameOf={nameOf} />
            <SeqStrip rotation={r} nameOf={nameOf} />
            {!r.paused && r.holderId && (
              <div className="turn-buttons">
                <button className="btn btn-secondary btn-sm" disabled={busy || (r.mode === 'schedule' && r.done)} onClick={() => quickAction(r, 'done')}><Check /> Done</button>
                {r.mode === 'queue' && <button className="btn btn-ghost btn-sm" disabled={busy} onClick={() => quickAction(r, 'skip')}><SkipForward /> Skip</button>}
              </div>
            )}
          </section>
        ))}
        <Panel title={<>People<span className="panel-count">{people.length || ''}</span></>}>
          <form className="panel-form" onSubmit={(e) => { e.preventDefault(); addPerson() }}>
            <input value={personName} onChange={(e) => setPersonName(e.target.value)} placeholder="Add a person" aria-label="Add a person" />
            <button className="btn btn-secondary btn-icon" disabled={!personName.trim() || busy} title="Add" aria-label="Add"><Plus /></button>
          </form>
          <div className="lines one">
            {people.map((p) => (
              <div key={p.id} className="line" data-item>
                <span className="row-text"><div>{p.name}</div></span>
                {p.usedIn.length > 0 && <span className="line-note">{p.usedIn.join(', ')}</span>}
                <ItemMenu item={{ kind: 'turnPerson', id: p.id, title: p.name }} canMove={p.usedIn.length === 0} onDelete={() => deletePerson(p)} />
              </div>
            ))}
          </div>
        </Panel>
      </div>

      {creating && (
        <NewRotationDialog people={people} onClose={() => setCreating(false)}
          onCreated={(s) => { setState(s); setCreating(false); toast('Rotation created.') }} />
      )}
    </PageShell>
  )
}
