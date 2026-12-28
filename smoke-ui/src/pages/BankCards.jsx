import { useState } from 'react'
import { Copy, CreditCard, Eye, EyeOff, Plus } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import Dialog from '../components/Dialog.jsx'
import EmptyState from '../components/EmptyState.jsx'
import Field from '../components/Field.jsx'
import SearchField from '../components/SearchField.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useCopy } from '../lib/useCopy.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import { trashApi } from '../api.js'
import ItemMenu from '../components/ItemMenu.jsx'
import { askConfirm } from '../lib/confirm.js'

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
  const { run } = useAsyncAction(toast)

  const copy = useCopy()
  // The change is applied to the list as it is now, not as it was when a question or a request started.
  const commit = (change) => { const next = change(kvGet(KEY, [])); setList(next); kvSet(KEY, next) }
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
    commit((all) => (editId ? all.map((c) => (c.id === editId ? item : c)) : [...all, item]))
    close()
  }
  const toggleReveal = (id) => setRevealed((prev) => {
    const next = new Set(prev)
    if (next.has(id)) next.delete(id)
    else next.add(id)
    return next
  })
  // A move to another workspace takes the row out once the copy has landed, so it does not ask again.
  const remove = async (c, viaMove) => {
    if (!viaMove && !(await askConfirm(`Move card "${c.name}" to the trash?`, { action: 'Move to trash' }))) return
    await run(() => trashApi.add([{ kind: 'bankCard', label: c.name, item: c }]), {
      onSuccess: () => commit((all) => all.filter((x) => x.id !== c.id)),
      onError: (e) => toast(`Not moved to the trash: ${e.message}`, 'error'),
    })
  }

  const needle = q.trim().toLowerCase()
  const shown = list
    .filter((c) => !needle || `${c.name} ${c.holder}`.toLowerCase().includes(needle))
    .sort((a, b) => a.name.localeCompare(b.name))
  const f = (k) => ({ value: form[k], onChange: (e) => setForm({ ...form, [k]: e.target.value }) })

  const add = <button className="btn btn-primary" onClick={() => setForm(empty)}><Plus /> Add card</button>

  return (
    <PageShell title="Bank cards" subtitle="Card details are stored on this PC without encryption, in the workspace database. Keep PINs and passwords in the Vault."
      status={list.length > 0 && <span title="Card details are stored on this PC without encryption, in the workspace database.">Not encrypted</span>}
      nav={list.length > 0 && <SearchField value={q} onChange={setQ} label="Search cards" />}
      actions={list.length > 0 && add}>
      <div className="card-grid">
        {shown.map((c) => {
          const show = revealed.has(c.id)
          return (
            <div key={c.id} data-item className="card bank-card">
              <div className="flex-between gap-8">
                <div className="row-text"><div className="list-title">{c.name}</div></div>
                <div className="flex gap-4 items-center">
                  <button className="btn btn-ghost btn-sm btn-icon" title={show ? 'Hide details' : 'Show details'} aria-label={`${show ? 'Hide' : 'Show'} details of ${c.name}`} aria-pressed={show} onClick={() => toggleReveal(c.id)}>
                    {show ? <EyeOff /> : <Eye />}
                  </button>
                  <ItemMenu item={{ kind: 'bankCard', id: c.id, title: c.name }}
                    extra={[{ label: 'Edit', onClick: () => { setEditId(c.id); setForm({ name: c.name, holder: c.holder, number: c.number, expiry: c.expiry, cvv2: c.cvv2 || '' }) } }]}
                    onDelete={({ viaMove } = {}) => remove(c, viaMove)} />
                </div>
              </div>

              <div>
                <div className="bank-card-number mono">
                  {show ? grouped(c.number) : `•••• •••• •••• ${last4(c.number)}`}
                </div>
                <div className="flex gap-6 items-center mt-8">
                  <button className="btn btn-secondary btn-sm" title="Copy number" onClick={() => copy(c.number, 'Card number')}>
                    <Copy /> Number
                  </button>
                  {c.cvv2 && (
                    <button className="btn btn-secondary btn-sm" title="Copy CVV2" onClick={() => copy(c.cvv2, 'CVV2')}>
                      <Copy /> CVV2
                    </button>
                  )}
                </div>
              </div>

              <div className="flex-between gap-12">
                <div className="row-text"><div className="list-sub">{c.holder}</div></div>
                <span className="row-status nums">
                  {c.expiry && <>Exp {c.expiry}</>}
                  {c.cvv2 && <> · CVV2 {show ? c.cvv2 : '•••'}</>}
                </span>
              </div>
            </div>
          )
        })}
      </div>
      {list.length === 0 && <EmptyState icon={CreditCard} title="No cards yet" action={add}>Card details are stored on this PC without encryption, in the workspace database. Keep PINs and passwords in the Vault.</EmptyState>}
      {list.length > 0 && shown.length === 0 && <EmptyState title="No matching cards" />}
      {form && (
        <Dialog title={editId ? 'Edit card' : 'New card'} onClose={close} guard
          footer={<><button className="btn btn-secondary" onClick={close}>Cancel</button>
            <button className="btn btn-primary" onClick={save} disabled={!form.name.trim() || digits(form.number).length < 12 || (digits(form.cvv2).length > 0 && digits(form.cvv2).length < 3)}>Save</button></>}>
          <Field label="Name"><input autoFocus placeholder="Bank and card" {...f('name')} /></Field>
          <Field label="Card holder"><input {...f('holder')} /></Field>
          <Field label="Card number"><input inputMode="numeric" autoComplete="off" spellCheck={false} {...f('number')} /></Field>
          <Field label="Expiry"><input placeholder="MM/YY" {...f('expiry')} /></Field>
          <Field label="CVV2"><input inputMode="numeric" maxLength={4} autoComplete="off" spellCheck={false} {...f('cvv2')} /></Field>
        </Dialog>
      )}
    </PageShell>
  )
}
