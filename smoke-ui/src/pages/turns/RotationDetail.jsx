import { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import {
  Check, SkipForward, Pause, Play, Trash2, Plus, X, ArrowUp, ArrowDown, ChevronLeft,
} from 'lucide-react'
import { turnsApi } from '../../api.js'
import { useToast } from '../../components/Toast.jsx'
import { useAsyncAction } from '../../lib/useAsyncAction.js'
import Loading from '../../components/Loading.jsx'
import PageShell from '../../components/PageShell.jsx'
import { fmtDate, fmtRange, fmtSince, fmtDateTime } from '../../lib/dateFmt.js'

const ACTION_LABEL = { done: 'done', skip: 'skipped', slot: 'done' }

export default function RotationDetail() {
  const { id } = useParams()
  const [state, setState] = useState(null)
  const [loadError, setLoadError] = useState(null)
  const [note, setNote] = useState('')
  const [confirmDelete, setConfirmDelete] = useState(false)
  const [hist, setHist] = useState({ records: [], total: 0 })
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

  useEffect(() => {
    if (!id) return
    turnsApi
      .getHistory(id)
      .then((data) => setHist(data.history))
      .catch(() => {})
  }, [id, rotation?.historyCount])

  const nameOf = useCallback(
    (pid) => state?.people.find((p) => p.id === pid)?.name ?? pid,
    [state],
  )

  async function loadOlder() {
    const data = await turnsApi.getHistory(id, hist.records.length)
    setHist((h) => ({ records: [...h.records, ...data.history.records], total: data.history.total }))
  }

  if (loadError) return <p className="text-secondary">{loadError}</p>
  if (!state) return <Loading label="rotation" />
  if (!rotation)
    return (
      <p className="text-secondary">
        Rotation not found. <a href="#/turns" onClick={(e) => { e.preventDefault(); navigate('/turns') }}>Back to Turns</a>
      </p>
    )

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

  async function deleteRotation() {
    const ok = await run(() => turnsApi.deleteRotation(id), {
      onSuccess: () => navigate('/turns'),
    })
    if (ok) toast('Rotation deleted.')
  }

  // ---------------------------------------------------------------- status

  const holder = rotation.holderId ? nameOf(rotation.holderId) : null
  const canDone = !rotation.paused && !(rotation.mode === 'schedule' && rotation.done)

  const statusNode = rotation.paused ? (
    <span className="text-secondary">
      <span className="big">Paused</span>
      {holder && <> — {holder}</>}
    </span>
  ) : rotation.mode === 'schedule' && rotation.notStarted ? (
    <span>
      <span className="big">{holder}</span> · starts {fmtDate(rotation.since)}
    </span>
  ) : (
    <span>
      <span className="big">{holder}</span>
      {' · '}
      {rotation.mode === 'schedule' ? fmtRange(rotation.since, rotation.until) : fmtSince(rotation.since)}
      {rotation.overdue && <span className="text-danger"> — overdue</span>}
      {rotation.done && <span className="text-secondary"> — done</span>}
    </span>
  )

  // ---------------------------------------------------------------- config

  return (
    <div>
      <PageShell
        title={
          <span>
            <a href="#/turns" className="back-link" onClick={(e) => { e.preventDefault(); navigate('/turns') }}>
              <ChevronLeft />
            </a>
            {rotation.name}
          </span>
        }
        subtitle={rotation.mode === 'schedule' ? 'Schedule rotation' : 'Queue rotation'}
        actions={
          <>
            <button
              className="btn btn-secondary btn-icon"
              onClick={togglePause}
              disabled={busy}
              title={rotation.paused ? 'Resume' : 'Pause'}
            >
              {rotation.paused ? <Play /> : <Pause />}
            </button>
            {confirmDelete ? (
              <button className="btn btn-danger" onClick={deleteRotation} disabled={busy}>
                <Trash2 /> Confirm delete
              </button>
            ) : (
              <button
                className="btn btn-ghost btn-icon"
                onClick={() => setConfirmDelete(true)}
                onMouseLeave={() => setConfirmDelete(false)}
                title="Delete rotation"
              >
                <Trash2 />
              </button>
            )}
          </>
        }
      >

      {/* Status + primary actions */}
      <div className="turns-status">
        {statusNode}
        {!rotation.paused && (
          <div className="turns-actions mt-8">
            <button className="btn btn-primary" onClick={() => act('done')} disabled={!canDone || busy}>
              <Check /> Mark done
            </button>
            {rotation.mode === 'queue' && (
              <button className="btn btn-secondary" onClick={() => act('skip')} disabled={busy}>
                <SkipForward /> Skip
              </button>
            )}
            <input
              className="turns-note"
              value={note}
              onChange={(e) => setNote(e.target.value)}
              placeholder="Note (optional)"
            />
          </div>
        )}
      </div>

      {/* Sequence strip */}
      <div className="section">
        <h2 className="section-title">Order</h2>
        <SeqStrip rotation={rotation} nameOf={nameOf} />
      </div>

      <ConfigSection rotation={rotation} people={state.people} onSaved={(data) => setState(data.state)} />

      {/* History */}
      <div className="section">
        <h2 className="section-title">History</h2>
        {hist.records.length === 0 ? (
          <p className="text-secondary">Nothing recorded yet.</p>
        ) : (
          <>
            <table>
              <thead>
                <tr>
                  <th>When</th>
                  <th>Person</th>
                  <th>Action</th>
                  <th>Note</th>
                </tr>
              </thead>
              <tbody>
                {hist.records.map((rec, i) => (
                  <tr key={`${rec.at}-${i}`}>
                    <td>{fmtDateTime(rec.at)}</td>
                    <td>{nameOf(rec.person)}</td>
                    <td>{ACTION_LABEL[rec.action] ?? rec.action}</td>
                    <td className="history-note">{rec.note || ''}</td>
                  </tr>
                ))}
              </tbody>
            </table>
            {hist.records.length < hist.total && (
              <button className="btn btn-ghost btn-sm mt-8" onClick={() => run(loadOlder)} disabled={busy}>
                Show older
              </button>
            )}
          </>
        )}
      </div>
      </PageShell>
    </div>
  )
}

// ---------------------------------------------------------------------------
// Sequence strip: the people in order, current position highlighted,
// upcoming dates under names for schedule rotations.
// ---------------------------------------------------------------------------
function SeqStrip({ rotation, nameOf }) {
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

// ---------------------------------------------------------------------------
// Config: inline-editable form. People/order/interval changes are staged and
// applied at the next handoff/slot boundary (the server says so via hasPending).
// ---------------------------------------------------------------------------
function ConfigSection({ rotation, people, onSaved }) {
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

  return (
    <div className="section">
      <h2 className="section-title">
        Settings
        {rotation.hasPending && (
          <span className="text-secondary hint-text">changes apply from the next cycle</span>
        )}
      </h2>

      <div className="grid-2">
        <div className="field">
          <label>Name</label>
          <input value={form.name} onChange={(e) => setForm((f) => ({ ...f, name: e.target.value }))} />
        </div>
        <div className="field">
          <label>Overdue after (days, 0 = off)</label>
          <input
            type="number"
            min="0"
            value={form.overdueAfterDays}
            onChange={(e) => setForm((f) => ({ ...f, overdueAfterDays: e.target.value }))}
          />
        </div>
        <div className="field">
          <label>{isSchedule ? 'First slot' : 'First turn'}</label>
          <select
            value={form.firstIndex}
            onChange={(e) => setForm((f) => ({ ...f, firstIndex: Number(e.target.value) }))}
            disabled={form.people.length === 0}
          >
            {form.people.map((pid, i) => (
              <option key={`${pid}-${i}`} value={i}>
                {people.find((p) => p.id === pid)?.name ?? pid}
              </option>
            ))}
          </select>
        </div>
        {isSchedule && (
          <div className="field">
            <label>Slot length (days)</label>
            <input
              type="number"
              min="1"
              value={form.intervalDays}
              onChange={(e) => setForm((f) => ({ ...f, intervalDays: e.target.value }))}
            />
          </div>
        )}
      </div>

      <div className="field">
        <label>People, in order</label>
        {form.people.map((pid, i) => (
          <div key={`${pid}-${i}`} className="chip-row">
            <span className="chip-index">{i + 1}</span>
            <span className="chip-name">{people.find((p) => p.id === pid)?.name ?? pid}</span>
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
              <button
                className="btn btn-ghost btn-icon btn-sm"
                onClick={() => setForm((f) => {
                  const first = f.people[f.firstIndex]
                  const next = f.people.filter((_, j) => j !== i)
                  return { ...f, people: next, firstIndex: next.indexOf(first) }
                })}
                title="Remove"
              >
                <X />
              </button>
            </span>
          </div>
        ))}
        <div className="flex gap-6 wrap mt-8">
          {people.map((p) => (
            <button
              key={p.id}
              type="button"
              className="btn btn-secondary btn-sm"
              onClick={() => setForm((f) => ({ ...f, people: [...f.people, p.id] }))}
            >
              <Plus /> {p.name}
            </button>
          ))}
        </div>
        <div className="hint">Add the same person twice to give them two slots in the cycle.</div>
      </div>

      <div className="field">
        {isSchedule ? (
          <label className="checkbox-label">
            <input
              type="checkbox"
              checked={form.skipWeekends}
              onChange={(e) => setForm((f) => ({ ...f, skipWeekends: e.target.checked }))}
            />
            Skip weekends
          </label>
        ) : (
          <>
            <label className="checkbox-label">
              <input
                type="checkbox"
                checked={form.carryOver}
                onChange={(e) => setForm((f) => ({ ...f, carryOver: e.target.checked }))}
              />
              Carry over skipped turns
            </label>
            <label className="checkbox-label">
              <input
                type="checkbox"
                checked={form.notify}
                onChange={(e) => setForm((f) => ({ ...f, notify: e.target.checked }))}
              />
              Toast when the turn changes
            </label>
          </>
        )}
      </div>

      <button className="btn btn-primary" onClick={save} disabled={!changed || !valid || busy}>
        Save settings
      </button>
    </div>
  )
}
