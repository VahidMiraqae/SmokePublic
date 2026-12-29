import { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { Check, SkipForward, Pause, Play } from 'lucide-react'
import { turnsApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import { useAsyncAction } from '../../lib/useAsyncAction.js'
import PagePending from '../../components/PagePending.jsx'
import PageShell from '../../components/PageShell.jsx'
import Panel from '../../components/Panel.jsx'
import ErrorText from '../../components/ErrorText.jsx'
import EmptyState from '../../components/EmptyState.jsx'
import ItemMenu from '../../components/ItemMenu.jsx'
import { fmtDateTime } from '../../lib/dateFmt.js'
import { askConfirm } from '../../lib/confirm.js'
import Field from '../../components/Field.jsx'
import Info from '../../components/Info.jsx'
import { FirstPerson, PEOPLE_HINT, PeopleOrder, SeqStrip, TurnNow } from './parts.jsx'

const ACTION_LABEL = { done: 'done', skip: 'skipped', slot: 'done' }

export default function RotationDetail() {
  const { id } = useParams()
  const [state, setState] = useState(null)
  const [loadError, setLoadError] = useState(null)
  const [note, setNote] = useState('')

  const [hist, setHist] = useState({ records: [], total: 0 })
  const [histError, setHistError] = useState('')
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

  const rotation = state?.rotations.find((r) => r.id === id)

  const loadHistory = useCallback(() => turnsApi.getHistory(id)
    .then((data) => { setHist(data.history); setHistError('') })
    .catch((e) => setHistError(e.message)), [id])
  useEffect(() => { loadHistory() }, [loadHistory, rotation?.historyCount])

  const nameOf = useCallback(
    (pid) => state?.people.find((p) => p.id === pid)?.name ?? pid,
    [state],
  )

  async function loadOlder() {
    const data = await turnsApi.getHistory(id, hist.records.length)
    setHist((h) => ({ records: [...h.records, ...data.history.records], total: data.history.total }))
  }

  if (!state) return <PagePending title="Turns" label="this rotation" error={loadError} onRetry={refresh} />
  if (!rotation) {
    return (
      <PageShell title="Turns" onBack={() => navigate('/turns')}>
        <EmptyState title="This rotation does not exist any more" action={<button className="btn btn-secondary" onClick={() => navigate('/turns')}>All rotations</button>} />
      </PageShell>
    )
  }

  async function act(action) {
    const api = action === 'done' ? turnsApi.done : turnsApi.skip
    const ok = await run(() => api(id, note.trim() || null), {
      onSuccess: (data) => {
        setState(data.state)
        setNote('')
      },
    })
    if (ok) toast(action === 'done' ? 'Marked done.' : 'Turn skipped.')
  }

  async function togglePause() {
    const api = rotation.paused ? turnsApi.resume : turnsApi.pause
    await run(() => api(id), { onSuccess: (data) => setState(data.state) })
  }

  // A move to another workspace takes the rotation out once the copy has landed, so it does not ask again.
  async function deleteRotation(viaMove) {
    if (!viaMove && !(await askConfirm(`Delete rotation "${rotation.name}"? Its history goes with it.`, { action: 'Delete rotation' }))) return
    const ok = await run(() => turnsApi.deleteRotation(id), {
      onSuccess: () => navigate('/turns'),
    })
    if (ok) toast('Rotation deleted.')
  }

  const canDone = !(rotation.mode === 'schedule' && rotation.done)

  return (
    <PageShell
      title={rotation.name}
      onBack={() => navigate('/turns')}
      status={rotation.mode === 'schedule' ? 'Schedule' : 'Queue'}
      actions={
        <>
          <button className="btn btn-ghost btn-icon" onClick={togglePause} disabled={busy}
            title={rotation.paused ? 'Resume' : 'Pause'} aria-label={rotation.paused ? 'Resume' : 'Pause'}>
            {rotation.paused ? <Play /> : <Pause />}
          </button>
          <ItemMenu item={{ kind: 'turnRotation', id: rotation.id, title: rotation.name }} canMove={!busy}
            onDelete={({ viaMove } = {}) => deleteRotation(viaMove)} />
        </>
      }
    >
      <ErrorText message={loadError} className="mb-8" onRetry={refresh} />
      <div className="board">
        <Panel title="Now">
          <TurnNow rotation={rotation} nameOf={nameOf} />
          {!rotation.paused && rotation.holderId && (
            <div className="turn-buttons">
              <button className="btn btn-primary" onClick={() => act('done')} disabled={!canDone || busy}><Check /> Done</button>
              {rotation.mode === 'queue' && <button className="btn btn-secondary" onClick={() => act('skip')} disabled={busy}><SkipForward /> Skip</button>}
              <input value={note} onChange={(e) => setNote(e.target.value)} placeholder="Note" aria-label="Note" />
            </div>
          )}
          <SeqStrip rotation={rotation} nameOf={nameOf} />
        </Panel>

        <ConfigPanel rotation={rotation} people={state.people} onSaved={(data) => setState(data.state)} />

        <Panel title={<>History<span className="panel-count">{hist.total || ''}</span></>}>
          <ErrorText message={histError} onRetry={loadHistory} />
          {!histError && hist.records.length === 0 && <span className="text-secondary">Nothing yet</span>}
          <div className="lines one">
            {hist.records.map((rec, i) => (
              <div key={`${rec.at}-${i}`} className="line">
                <span className="row-text">
                  <div>{nameOf(rec.person)} <span className="muted">{ACTION_LABEL[rec.action] ?? rec.action}</span></div>
                  {rec.note && <div className="list-sub" title={rec.note}>{rec.note}</div>}
                </span>
                <span className="line-note num">{fmtDateTime(rec.at)}</span>
              </div>
            ))}
          </div>
          {hist.records.length < hist.total && (
            <button className="btn btn-ghost btn-sm" onClick={() => run(loadOlder)} disabled={busy}>Show older</button>
          )}
        </Panel>
      </div>
    </PageShell>
  )
}

// ---------------------------------------------------------------------------
// Config: inline-editable form. People/order/interval changes are staged and
// applied at the next handoff/slot boundary (the server says so via hasPending).
// ---------------------------------------------------------------------------
function ConfigPanel({ rotation, people, onSaved }) {
  const [form, setForm] = useState(null)
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  // Effective config: staged (pending) values win over the live ones, so the
  // form shows what the user last saved, not what the current cycle still uses.
  const eff = useMemo(() => {
    const ps = rotation.pendingSchedule
    const effPeople = rotation.pendingPeople ?? rotation.people
    return {
      people: effPeople,
      firstIndex: ps ? ps.firstIndex : rotation.firstIndex,
      intervalDays: ps ? ps.intervalDays : rotation.intervalDays,
      skipWeekends: ps ? ps.skipWeekends : rotation.skipWeekends,
    }
  }, [rotation])

  useEffect(() => {
    setForm({
      name: rotation.name,
      people: [...eff.people],
      firstIndex: Math.min(eff.firstIndex, Math.max(0, eff.people.length - 1)),
      intervalDays: eff.intervalDays,
      skipWeekends: eff.skipWeekends,
      carryOver: rotation.carryOver,
      notify: rotation.notify,
      overdueAfterDays: rotation.overdueAfterDays,
    })
    // Reset the form whenever the rotation changes (save, pause, handoff…).
  }, [rotation]) // eslint-disable-line react-hooks/exhaustive-deps

  if (!form) return null

  const isSchedule = rotation.mode === 'schedule'
  const changed =
    form.name !== rotation.name ||
    form.people.length !== eff.people.length ||
    form.people.some((pid, i) => pid !== eff.people[i]) ||
    form.firstIndex !== eff.firstIndex ||
    form.intervalDays !== eff.intervalDays ||
    form.skipWeekends !== eff.skipWeekends ||
    form.carryOver !== rotation.carryOver ||
    form.notify !== rotation.notify ||
    form.overdueAfterDays !== rotation.overdueAfterDays

  const valid = form.name.trim().length > 0 && form.people.length > 0

  async function save() {
    if (!valid) return
    await run(
      () =>
        turnsApi.updateRotation(rotation.id, {
          name: form.name,
          mode: rotation.mode,
          people: form.people,
          firstIndex: form.firstIndex,
          anchorDate: rotation.anchorDate,
          intervalDays: isSchedule ? Number(form.intervalDays) || 1 : 1,
          skipWeekends: isSchedule ? form.skipWeekends : false,
          carryOver: !isSchedule ? form.carryOver : false,
          notify: !isSchedule ? form.notify : false,
          overdueAfterDays: Number(form.overdueAfterDays) || 0,
        }),
      { onSuccess: onSaved },
    )
  }

  const set = (patch) => setForm((f) => ({ ...f, ...patch }))
  const check = (key, label) => (
    <label><input type="checkbox" checked={form[key]} onChange={(e) => set({ [key]: e.target.checked })} /> {label}</label>
  )

  return (
    <Panel title="Settings" actions={<button className="btn btn-secondary btn-sm" onClick={save} disabled={!changed || !valid || busy}>Save</button>}>
      {rotation.hasPending && <div className="text-warning">Changes apply from the next cycle</div>}
      <div>
        <div className="form-grid">
          <Field label="Name"><input value={form.name} onChange={(e) => set({ name: e.target.value })} /></Field>
          <Field label="Overdue after (days)" hint="0 turns this off."><input type="number" min="0" value={form.overdueAfterDays} onChange={(e) => set({ overdueAfterDays: e.target.value })} /></Field>
          <Field label={isSchedule ? 'First slot' : 'First turn'}><FirstPerson people={people} value={form} onChange={set} /></Field>
          {isSchedule && <Field label="Slot length (days)"><input type="number" min="1" value={form.intervalDays} onChange={(e) => set({ intervalDays: e.target.value })} /></Field>}
        </div>
        <div className="field">
          <div className="field-head"><label>People, in order</label><Info>{PEOPLE_HINT}</Info></div>
          <PeopleOrder people={people} value={form} onChange={set} />
        </div>
        <div className="form-checks">
          {isSchedule ? check('skipWeekends', 'Skip weekends') : <>{check('carryOver', 'Carry over skipped turns')}{check('notify', 'Tell me when the turn changes')}</>}
        </div>
      </div>
    </Panel>
  )
}
