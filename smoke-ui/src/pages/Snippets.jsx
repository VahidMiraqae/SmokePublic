import { useState } from 'react'
import { Code2, Copy, Plus } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import Dialog from '../components/Dialog.jsx'
import EmptyState from '../components/EmptyState.jsx'
import Field from '../components/Field.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import SearchField from '../components/SearchField.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useCopy } from '../lib/useCopy.js'
import { clickable } from '../lib/clickable.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import { askConfirm } from '../lib/confirm.js'
import { trashApi } from '../api.js'

const KEY = 'smoke.snippets'
const empty = { name: '', tags: '', text: '' }
const uid = () => Math.random().toString(36).slice(2, 10)

export default function Snippets() {
  const toast = useToast()
  const copyText = useCopy()
  const [list, setList] = useState(() => kvGet(KEY, []))
  const [q, setQ] = useState('')
  const [form, setForm] = useState(null)
  const [editId, setEditId] = useState(null)
  const { run } = useAsyncAction(toast)

  // The change is applied to the list as it is now, not as it was when a question or a request started.
  const commit = (change) => { const next = change(kvGet(KEY, [])); setList(next); kvSet(KEY, next) }
  const close = () => { setForm(null); setEditId(null) }
  const save = () => {
    const item = { id: editId || uid(), ...form, name: form.name.trim() }
    commit((all) => (editId ? all.map((s) => (s.id === editId ? item : s)) : [...all, item]))
    close()
  }
  const copy = (s) => copyText(s.text, `"${s.name}"`)
  // A move to another workspace takes the row out once the copy has landed, so it does not ask again.
  const remove = async (s, viaMove) => {
    if (!viaMove && !(await askConfirm(`Move snippet "${s.name}" to the trash?`, { action: 'Move to trash' }))) return
    await run(() => trashApi.add([{ kind: 'snippet', label: s.name, item: s }]), {
      onSuccess: () => commit((all) => all.filter((x) => x.id !== s.id)),
      onError: (e) => toast(`Not moved to the trash: ${e.message}`, 'error'),
    })
  }

  const needle = q.trim().toLowerCase()
  const shown = list
    .filter((s) => !needle || `${s.name} ${s.tags} ${s.text}`.toLowerCase().includes(needle))
    .sort((a, b) => a.name.localeCompare(b.name))
  const f = (k) => ({ value: form[k], onChange: (e) => setForm({ ...form, [k]: e.target.value }) })
  const add = <button className="btn btn-primary" onClick={() => setForm(empty)}><Plus /> Add snippet</button>

  return (
    <PageShell title="Snippets" subtitle="Reusable commands and text. Click one to copy it."
      width={{ storageKey: 'pages.width.snippets', defaultWidth: 860 }} actions={list.length > 0 && add}>
      {list.length > 0 && <div className="toolbar"><SearchField value={q} onChange={setQ} label="Search snippets" /></div>}
      <div className="list">
        {shown.map((s) => (
          <div key={s.id} className="list-row clickable" title="Copy" {...clickable(() => copy(s))}>
            <div className="row-text">
              <div><span className="list-title">{s.name}</span> {s.tags && <span className="list-sub">{s.tags}</span>}</div>
              <div className="list-sub mono">{s.text}</div>
            </div>
            <Copy className="row-hint" aria-hidden="true" />
            <ItemMenu item={{ kind: 'snippet', id: s.id, title: s.name }}
              extra={[{ label: 'Edit', onClick: () => { setEditId(s.id); setForm({ name: s.name, tags: s.tags, text: s.text }) } }]}
              onDelete={({ viaMove } = {}) => remove(s, viaMove)} />
          </div>
        ))}
      </div>
      {list.length === 0 && <EmptyState icon={Code2} title="No snippets yet" action={add}>Keep the commands and texts you type again and again here, and copy them with one click.</EmptyState>}
      {list.length > 0 && shown.length === 0 && <EmptyState title="No matching snippets" />}
      {form && (
        <Dialog title={editId ? 'Edit snippet' : 'New snippet'} onClose={close} guard
          footer={<><button className="btn btn-secondary" onClick={close}>Cancel</button>
            <button className="btn btn-primary" onClick={save} disabled={!form.name.trim() || !form.text.trim()}>Save</button></>}>
          <Field label="Name"><input autoFocus {...f('name')} /></Field>
          <Field label="Tags"><input placeholder="git, docker" {...f('tags')} /></Field>
          <Field label="Text"><textarea className="mono" rows={8} spellCheck={false} {...f('text')} /></Field>
        </Dialog>
      )}
    </PageShell>
  )
}
