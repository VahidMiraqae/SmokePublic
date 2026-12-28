import { useEffect, useState } from 'react'
import { Check, CircleDot, Plus, Search, Trash2 } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import EmptyState from '../components/EmptyState.jsx'
import ErrorText from '../components/ErrorText.jsx'
import Field from '../components/Field.jsx'
import Loading from '../components/Loading.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { bearingApi } from '../lib/bearingApi.js'
import './Bearings.css'

// Bearings: what the bearing has to do on the left, the ranked matches from the local catalogue on the right, and the
// ones that were kept below.

const TYPES = ['Deep groove ball']
const blank = { type: TYPES[0], bore: '', odMax: '', widthMax: '', speedMin: '', loadMin: '', q: '' }
const num = (text) => (text === '' ? null : Number(text))
const orDash = (value) => value ?? '—'

export default function Bearings() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [form, setForm] = useState(blank)
  const [found, setFound] = useState(null)
  const [kept, setKept] = useState(null)
  const [error, setError] = useState('')
  const loadKept = () => bearingApi.shortlist().then((r) => { setKept(r.items); setError('') }).catch((e) => setError(e.message))
  useEffect(() => { loadKept() }, [])

  const recommend = (e) => {
    e.preventDefault()
    run(() => bearingApi.recommend({
      type: form.type, boreMin: num(form.bore), boreMax: num(form.bore), odMax: num(form.odMax), widthMax: num(form.widthMax),
      speedMin: num(form.speedMin), loadMin: num(form.loadMin), q: form.q.trim() || null,
    }), { onSuccess: setFound })
  }
  const keep = (id) => run(async () => { await bearingApi.keep(id, null); await loadKept() })
  const remove = (id) => run(async () => { await bearingApi.remove(id); await loadKept() })
  const saveNote = (entry, note) => {
    if (note.trim() === entry.note) return
    run(async () => { await bearingApi.keep(entry.id, note); await loadKept() })
  }
  const field = (key, label) => (
    <Field label={label}>
      <input className="input" type="number" min="0" step="any" value={form[key]} onChange={(e) => setForm({ ...form, [key]: e.target.value })} />
    </Field>
  )

  return (
    <PageShell title="Bearings" subtitle="Metric deep groove ball bearings, series 62 and 63, bore 10 to 50 mm, from a catalogue on this PC.">
      <div className="bear-layout">
        <form className="card block" onSubmit={recommend}>
          <Field label="Type">
            <select className="input" value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value })}>
              {TYPES.map((t) => <option key={t}>{t}</option>)}
            </select>
          </Field>
          {field('bore', 'Bore (mm)')}
          <div className="bear-pair">
            {field('odMax', 'Max. OD (mm)')}
            {field('widthMax', 'Max. width (mm)')}
            {field('speedMin', 'Min. speed (rpm)')}
            {field('loadMin', 'Min. load C (kN)')}
          </div>
          <Field label="Designation or vendor">
            <input className="input" value={form.q} onChange={(e) => setForm({ ...form, q: e.target.value })} />
          </Field>
          <button type="submit" className="btn btn-primary" disabled={busy}><Search /> Recommend</button>
        </form>

        <div>
          <div className="text-warning bear-warning">Confirm load and speed ratings in the vendor's catalogue before you specify a bearing into a machine. This catalogue holds dimensions only.</div>
          {!found && <EmptyState icon={CircleDot} title="Enter what you need">The bore is the best place to start. Leave empty what does not matter.</EmptyState>}
          {found?.items.length === 0 && (
            <EmptyState title="Nothing matches">{found.notes.map((n) => <div key={n}>{n}</div>)}</EmptyState>
          )}
          {found?.items.length > 0 && (
            <div className="bear-results">
              <table>
                <thead><tr><th>Designation</th><th>Bore × outside × width</th><th>C / C0 (kN)</th><th>Grease / oil (rpm)</th><th>Vendors</th><th /></tr></thead>
                <tbody>
                  {found.items.map(({ bearing: b, reasons }) => {
                    const isKept = kept?.some((k) => k.id === b.id)
                    return (
                      <tr key={b.id}>
                        <td><strong>{b.designation}</strong><div className="bear-why">{b.type}, series {b.series}</div></td>
                        <td><span className="bear-number">{b.bore} × {b.outerDiameter} × {b.width} mm</span><div className="bear-why">{reasons.join('. ')}</div></td>
                        <td className="bear-number">{orDash(b.dynamicLoadC)} / {orDash(b.staticLoadC)}</td>
                        <td className="bear-number">{orDash(b.limitingSpeedGrease)} / {orDash(b.limitingSpeedOil)}</td>
                        <td>{b.vendors.join(', ')}
                          <details className="bear-names"><summary>Shielded and sealed names</summary>{b.suffixes.map((s) => <div key={s}>{s}</div>)}</details>
                        </td>
                        <td><button className="btn btn-secondary btn-sm" disabled={busy || isKept} onClick={() => keep(b.id)}>{isKept ? <><Check /> Kept</> : <><Plus /> Keep</>}</button></td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>

      <section className="bear-shortlist">
        <h2 className="card-title">Shortlist</h2>
        <ErrorText message={error} />
        {!kept && !error && <Loading label="the shortlist" />}
        {kept?.length === 0 && <div className="text-secondary">Bearings you keep appear here.</div>}
        <div className="list">
          {kept?.map((k) => (
            <div key={k.id} className="list-row">
              <strong>{k.designation}</strong>
              <div className="flex-1">
                <input key={k.note} className="input bear-note" aria-label={`Note for ${k.designation}`} placeholder="Add a note" defaultValue={k.note}
                  onBlur={(e) => saveNote(k, e.target.value)} onKeyDown={(e) => e.key === 'Enter' && e.target.blur()} />
              </div>
              <div className="row-actions always">
                <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Remove" aria-label={`Remove ${k.designation}`} disabled={busy} onClick={() => remove(k.id)}><Trash2 /></button>
              </div>
            </div>
          ))}
        </div>
      </section>
    </PageShell>
  )
}
