import { useState } from 'react'
import { Copy, Eye, EyeOff, Pencil, Plus, Trash2 } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import Dialog from '../components/Dialog.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import { trashApi } from '../api.js'

const KEY = 'ashort.bankCards'
const empty = { name: '', holder: '', number: '', expiry: '' }
const uid = () => Math.random().toString(36).slice(2, 10)
const digits = (s) => s.replace(/\D/g, '')
const grouped = (s) => digits(s).replace(/(.{4})/g, '$1 ').trim()
const last4 = (s) => digits(s).slice(-4)

export default function BankCards() {
  const toast = useToast()
  const [list, setList] = useState(() => kvGet(KEY, []))
  const [q, setQ] = useState('')
  const [form, setForm] = useState(null)
  const [editId, setEditId] = useState(null)
  const [revealed, setRevealed] = useState(() => new Set())
  const { busy, run } = useAsyncAction(toast)

  const commit = (next) => { setList(next); kvSet(KEY, next) }
  const close = () => { setForm(null); setEditId(null) }
  const save = () => {
    const item = { id: editId || uid(), name: form.name.trim(), holder: form.holder.trim(), number: digits(form.number), expiry: form.expiry.trim() }
    commit(editId ? list.map((c) => (c.id === editId ? item : c)) : [...list, item])
    close()
  }
  const copy = (text, what) => navigator.clipboard.writeText(text).then(
    () => toast(`${what} copied`, 'success'),
    (e) => toast(`Copy failed: ${e.message}`, 'error'),
  )
  const toggleReveal = (id) => setRevealed((prev) => {
    const next = new Set(prev)
    if (next.has(id)) next.delete(id)
    else next.add(id)
    return next
  })
  const remove = async (c) => {
    if (!confirm(`Move card "${c.name}" to the trash?`)) return
    await run(() => trashApi.add([{ kind: 'bankCard', label: c.name, item: c }]), {
      onSuccess: () => commit(list.filter((x) => x.id !== c.id)),
      onError: (e) => toast(`Not moved to the trash: ${e.message}`, 'error'),
    })
  }

  const needle = q.trim().toLowerCase()
  const shown = list
    .filter((c) => !needle || `${c.name} ${c.holder}`.toLowerCase().includes(needle))
    .sort((a, b) => a.name.localeCompare(b.name))
  const f = (k) => ({ value: form[k], onChange: (e) => setForm({ ...form, [k]: e.target.value }) })

  return (
    <>
      <PageHeader title="Bank cards" subtitle="Your cards. Copy the number or the expiry date with one click."
        actions={<button className="btn btn-primary" onClick={() => setForm(empty)}><Plus /> Add card</button>} />
      <div className="flex gap-6 items-center" style={{ marginBottom: 12 }}>
        <input className="input" style={{ flex: 1 }} placeholder="Search cards" value={q} onChange={(e) => setQ(e.target.value)} />
      </div>
      {shown.map((c) => {
        const show = revealed.has(c.id)
        return (
          <div key={c.id} className="flex gap-8 items-center" style={{ padding: '8px 0', borderBottom: '1px solid var(--border)' }}>
            <div style={{ flex: 1, minWidth: 0 }}>
              <div style={{ fontWeight: 500 }}>{c.name}</div>
              <div className="text-secondary" style={{ fontSize: 12 }}>{c.holder}{c.holder && c.expiry ? ' · ' : ''}{c.expiry && `Expires ${c.expiry}`}</div>
              <div style={{ fontFamily: 'monospace' }}>{show ? grouped(c.number) : `•••• •••• •••• ${last4(c.number)}`}</div>
            </div>
            <button className="btn btn-ghost btn-sm btn-icon" title={show ? 'Hide number' : 'Show number'} onClick={() => toggleReveal(c.id)}>
              {show ? <EyeOff /> : <Eye />}
            </button>
            <button className="btn btn-ghost btn-sm btn-icon" title="Copy number" onClick={() => copy(c.number, 'Card number')}><Copy /></button>
            <button className="btn btn-ghost btn-sm btn-icon" title="Edit" onClick={() => { setEditId(c.id); setForm({ name: c.name, holder: c.holder, number: c.number, expiry: c.expiry }) }}><Pencil /></button>
            <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete" disabled={busy} onClick={() => remove(c)}><Trash2 /></button>
          </div>
        )
      })}
      {shown.length === 0 && <p className="text-secondary">{needle ? 'No matching cards.' : 'No cards yet.'}</p>}
      {form && (
        <Dialog title={editId ? 'Edit card' : 'New card'} onClose={close}
          footer={<><button className="btn btn-secondary" onClick={close}>Cancel</button>
            <button className="btn btn-primary" onClick={save} disabled={!form.name.trim() || digits(form.number).length < 12}>Save</button></>}>
          <div className="field"><label>Name</label><input className="input" autoFocus placeholder="Bank and card" {...f('name')} /></div>
          <div className="field"><label>Card holder</label><input className="input" {...f('holder')} /></div>
          <div className="field"><label>Card number</label><input className="input" inputMode="numeric" spellCheck={false} {...f('number')} /></div>
          <div className="field"><label>Expiry</label><input className="input" placeholder="MM/YY" {...f('expiry')} /></div>
        </Dialog>
      )}
    </>
  )
}
