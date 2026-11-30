import { useEffect, useState } from 'react'
import { Pencil, Plus, Search, Trash2 } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import Dialog from '../components/Dialog.jsx'
import ListRow from '../components/ListRow.jsx'
import Loading from '../components/Loading.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { envApi } from '../api.js'

const mono = { fontFamily: 'monospace' }
const valueStyle = { ...mono, fontSize: 12, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }

export default function Environment() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const [vars, setVars] = useState(null) // { user, system }
  const [q, setQ] = useState('')
  const [form, setForm] = useState(null) // { name, value, editing }

  useEffect(() => { envApi.list().then(setVars).catch((e) => toast(e.message, 'error')) }, [toast])

  if (!vars) return <Loading label="environment" />

  const needle = q.trim().toLowerCase()
  const match = (v) => !needle || `${v.name} ${v.value}`.toLowerCase().includes(needle)
  const user = vars.user.filter(match)
  const system = vars.system.filter(match)

  const save = () => run(() => envApi.setUser(form.name.trim(), form.value), { onSuccess: (r) => { setVars(r); setForm(null) } })
  const remove = (v) => {
    if (!confirm(`Delete the user variable "${v.name}"? Programs started after this will not receive it.`)) return
    run(() => envApi.removeUser(v.name), { onSuccess: setVars })
  }

  const row = (v, editable) => (
    <ListRow
      key={v.name}
      leading={
        <div style={{ minWidth: 0 }}>
          <div style={{ ...mono, fontWeight: 600 }}>{v.name}</div>
          <div className="text-secondary" title={v.value} style={valueStyle}>{v.value}</div>
        </div>
      }
      actions={editable && (
        <>
          <button className="btn btn-ghost btn-sm btn-icon" title="Edit" disabled={busy}
            onClick={() => setForm({ name: v.name, value: v.value, editing: true })}><Pencil /></button>
          <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete" disabled={busy} onClick={() => remove(v)}><Trash2 /></button>
        </>
      )}
    />
  )

  return (
    <>
      <PageHeader
        title="Environment variables"
        subtitle="Variables that programs started on this PC receive. User variables can be changed here; system variables are read-only."
        actions={<button className="btn btn-primary" onClick={() => setForm({ name: '', value: '', editing: false })}><Plus /> Add variable</button>}
      />
      <div className="flex gap-6 items-center" style={{ marginBottom: 12 }}>
        <Search size={16} />
        <input className="input" style={{ flex: 1 }} placeholder="Search variables" value={q} onChange={(e) => setQ(e.target.value)} />
      </div>

      <div className="text-secondary" style={{ margin: '16px 0 8px' }}>User variables</div>
      <div className="list">{user.map((v) => row(v, true))}</div>
      {user.length === 0 && <p className="text-secondary">{needle ? 'No matching user variables.' : 'No user variables yet.'}</p>}

      <div className="text-secondary" style={{ margin: '16px 0 8px' }}>System variables (read-only)</div>
      <div className="list">{system.map((v) => row(v, false))}</div>
      {system.length === 0 && <p className="text-secondary">{needle ? 'No matching system variables.' : 'No system variables.'}</p>}

      {form && (
        <Dialog title={form.editing ? `Edit ${form.name}` : 'New variable'} onClose={() => setForm(null)}
          footer={<>
            <button className="btn btn-secondary" onClick={() => setForm(null)}>Cancel</button>
            <button className="btn btn-primary" onClick={save} disabled={busy || !form.name.trim() || !form.value}>Save</button>
          </>}>
          {!form.editing && (
            <div className="field"><label>Name</label>
              <input className="input" autoFocus spellCheck={false} style={mono} value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })} />
            </div>
          )}
          <div className="field"><label>Value</label>
            <textarea className="input" rows={4} spellCheck={false} autoFocus={form.editing} style={mono} value={form.value}
              onChange={(e) => setForm({ ...form, value: e.target.value })} />
          </div>
        </Dialog>
      )}
    </>
  )
}
