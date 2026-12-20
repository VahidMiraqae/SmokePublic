import { useState } from 'react'
import { Copy, Eye, EyeOff, Plus } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ResizablePage from '../components/ResizablePage.jsx'
import Dialog from '../components/Dialog.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import { trashApi } from '../api.js'
import ItemMenu from '../components/ItemMenu.jsx'

const KEY = 'smoke.bankCards'
const empty = { name: '', holder: '', number: '', expiry: '', cvv2: '' }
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
    const item = {
      id: editId || uid(),
      name: form.name.trim(),
      holder: form.holder.trim(),
      number: digits(form.number),
      expiry: form.expiry.trim(),
      cvv2: digits(form.cvv2),
    }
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
  // A move to another workspace takes the row out once the copy has landed, so it does not ask again.
  const remove = async (c, viaMove) => {
    if (!viaMove && !confirm(`Move card "${c.name}" to the trash?`)) return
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

  const iconBtn = { padding: 4, color: 'var(--text-secondary)' }

  return (
    <ResizablePage storageKey="pages.width.bankCards" defaultWidth={720}>
      <PageShell title="Bank cards" subtitle="Your cards. Reveal a number, or copy the number or CVV2 with one click."
        actions={<button className="btn btn-primary" onClick={() => setForm(empty)}><Plus /> Add card</button>}>
      <div className="flex gap-6 items-center" style={{ marginBottom: 12 }}>
        <input className="input" style={{ flex: 1 }} placeholder="Search cards" value={q} onChange={(e) => setQ(e.target.value)} />
      </div>
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(300px, 1fr))', gap: 14 }}>
        {shown.map((c) => {
          const show = revealed.has(c.id)
          return (
            <div key={c.id} style={{
              aspectRatio: '1.7 / 1', borderRadius: 14, padding: 16, display: 'flex', flexDirection: 'column',
              justifyContent: 'space-between', border: '1px solid var(--border-strong)',
              background: 'linear-gradient(135deg, var(--surface-muted, #1f2329), var(--surface, #15181d))',
              boxShadow: '0 1px 2px rgba(0,0,0,0.25)', minWidth: 0,
            }}>
              <div className="flex gap-8 items-center" style={{ justifyContent: 'space-between' }}>
                <div style={{ fontWeight: 600, minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{c.name}</div>
                <div className="flex gap-4 items-center">
                  <button className="btn btn-ghost btn-sm btn-icon" style={iconBtn} title={show ? 'Hide details' : 'Show details'} onClick={() => toggleReveal(c.id)}>
                    {show ? <EyeOff /> : <Eye />}
                  </button>
                  <ItemMenu item={{ kind: 'bankCard', id: c.id, title: c.name }}
                    extra={[{ label: 'Edit', onClick: () => { setEditId(c.id); setForm({ name: c.name, holder: c.holder, number: c.number, expiry: c.expiry, cvv2: c.cvv2 || '' }) } }]}
                    onDelete={({ viaMove } = {}) => remove(c, viaMove)} />
                </div>
              </div>

              <div>
                <div style={{ fontFamily: 'monospace', fontSize: 18, letterSpacing: 1, whiteSpace: 'nowrap' }}>
                  {show ? grouped(c.number) : `•••• •••• •••• ${last4(c.number)}`}
                </div>
                <div className="flex gap-6 items-center" style={{ marginTop: 4 }}>
                  <button className="btn btn-ghost btn-sm" style={{ padding: '2px 6px' }} title="Copy number" onClick={() => copy(c.number, 'Card number')}>
                    <Copy /> Number
                  </button>
                  {c.cvv2 && (
                    <button className="btn btn-ghost btn-sm" style={{ padding: '2px 6px' }} title="Copy CVV2" onClick={() => copy(c.cvv2, 'CVV2')}>
                      <Copy /> CVV2
                    </button>
                  )}
                </div>
              </div>

              <div className="flex gap-12 items-center" style={{ justifyContent: 'space-between', fontSize: 12 }}>
                <span className="text-secondary" style={{ minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{c.holder}</span>
                <span className="text-secondary" style={{ whiteSpace: 'nowrap' }}>
                  {c.expiry && <>Exp {c.expiry}</>}
                  {c.cvv2 && <> · CVV2 {show ? c.cvv2 : '•••'}</>}
                </span>
              </div>
            </div>
          )
        })}
      </div>
      {shown.length === 0 && <p className="text-secondary">{needle ? 'No matching cards.' : 'No cards yet.'}</p>}
      {form && (
        <Dialog title={editId ? 'Edit card' : 'New card'} onClose={close}
          footer={<><button className="btn btn-secondary" onClick={close}>Cancel</button>
            <button className="btn btn-primary" onClick={save} disabled={!form.name.trim() || digits(form.number).length < 12 || (digits(form.cvv2).length > 0 && digits(form.cvv2).length < 3)}>Save</button></>}>
          <div className="field"><label>Name</label><input className="input" autoFocus placeholder="Bank and card" {...f('name')} /></div>
          <div className="field"><label>Card holder</label><input className="input" {...f('holder')} /></div>
          <div className="field"><label>Card number</label><input className="input" inputMode="numeric" spellCheck={false} {...f('number')} /></div>
          <div className="field"><label>Expiry</label><input className="input" placeholder="MM/YY" {...f('expiry')} /></div>
          <div className="field"><label>CVV2</label><input className="input" inputMode="numeric" maxLength={4} autoComplete="off" spellCheck={false} {...f('cvv2')} /></div>
        </Dialog>
      )}
      </PageShell>
    </ResizablePage>
  )
}
