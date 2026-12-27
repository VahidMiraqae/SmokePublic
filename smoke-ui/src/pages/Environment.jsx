import { useState } from 'react'
import { Pencil, Plus, Trash2 } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import Dialog from '../components/Dialog.jsx'
import ListRow from '../components/ListRow.jsx'
import EmptyState from '../components/EmptyState.jsx'
import Field from '../components/Field.jsx'
import PagePending from '../components/PagePending.jsx'
import SearchField from '../components/SearchField.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useResource } from '../lib/useResource.js'
import { envApi } from '../api.js'
import { askConfirm } from '../lib/confirm.js'

export default function Environment() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const { data: vars, setData: setVars, error, reload } = useResource(envApi.list) // { user, system }
  const [q, setQ] = useState('')
  const [form, setForm] = useState(null) // { name, value, editing }

  if (!vars) return <PagePending title="Environment variables" label="the variables" error={error} onRetry={reload} />

  const needle = q.trim().toLowerCase()
  const match = (v) => !needle || `${v.name} ${v.value}`.toLowerCase().includes(needle)
  const user = vars.user.filter(match)
  const system = vars.system.filter(match)

  const save = () => run(() => envApi.setUser(form.name.trim(), form.value), { onSuccess: (r) => { setVars(r); setForm(null) } })
  const remove = async (v) => {
    if (!(await askConfirm(`Delete the user variable "${v.name}"? Programs started after this will not receive it.`, { action: 'Delete' }))) return
    run(() => envApi.removeUser(v.name), { onSuccess: setVars })
  }

  const row = (v, editable) => (
    <ListRow
      key={v.name}
      leading={
        <div className="row-text">
          <div className="list-title mono">{v.name}</div>
          <div className="list-sub mono" title={v.value}>{v.value}</div>
        </div>
      }
      actions={editable && (
        <>
          <button className="btn btn-ghost btn-sm btn-icon" title="Edit" aria-label={`Edit ${v.name}`} disabled={busy}
            onClick={() => setForm({ name: v.name, value: v.value, editing: true })}><Pencil /></button>
          <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete" aria-label={`Delete ${v.name}`} disabled={busy} onClick={() => remove(v)}><Trash2 /></button>
        </>
      )}
    />
  )

  return (
    <PageShell
      title="Environment variables"
      subtitle="Variables that programs started on this PC receive. User variables can be changed here; system variables are read-only."
      actions={<button className="btn btn-primary" onClick={() => setForm({ name: '', value: '', editing: false })}><Plus /> Add variable</button>}
    >
      <div className="toolbar"><SearchField value={q} onChange={setQ} label="Search variables" /></div>

      <h2 className="group-label">User variables</h2>
      <div className="list">{user.map((v) => row(v, true))}</div>
      {user.length === 0 && <EmptyState title={needle ? 'No matching user variables' : 'No user variables yet'} />}

      <h2 className="group-label">System variables (read-only)</h2>
      <div className="list">{system.map((v) => row(v, false))}</div>
      {system.length === 0 && <EmptyState title={needle ? 'No matching system variables' : 'No system variables'} />}

      {form && (
        <Dialog title={form.editing ? `Edit ${form.name}` : 'New variable'} onClose={() => setForm(null)} guard
          footer={<>
            <button className="btn btn-secondary" onClick={() => setForm(null)}>Cancel</button>
            <button className="btn btn-primary" onClick={save} disabled={busy || !form.name.trim() || !form.value}>Save</button>
          </>}>
          {!form.editing && (
            <Field label="Name">
              <input className="mono" autoFocus spellCheck={false} value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })} />
            </Field>
          )}
          <Field label="Value">
            <textarea className="mono" rows={4} spellCheck={false} autoFocus={form.editing} value={form.value}
              onChange={(e) => setForm({ ...form, value: e.target.value })} />
          </Field>
        </Dialog>
      )}
    </PageShell>
  )
}
