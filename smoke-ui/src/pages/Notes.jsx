import { useEffect, useMemo, useRef, useState } from 'react'
import { Image as ImageIcon, Pin, PinOff, Trash2, X, Search, Download, Upload } from 'lucide-react'
import { notesApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import PageHeader from '../components/PageHeader.jsx'
import Dialog from '../components/Dialog.jsx'
import Loading from '../components/Loading.jsx'

const MAX_DIM = 1280

// Downscale to keep notes.json small; returns a JPEG/PNG data URL.
function readImage(file) {
  return new Promise((resolve, reject) => {
    const url = URL.createObjectURL(file)
    const img = new Image()
    img.onload = () => {
      const scale = Math.min(1, MAX_DIM / Math.max(img.width, img.height))
      const c = document.createElement('canvas')
      c.width = Math.round(img.width * scale)
      c.height = Math.round(img.height * scale)
      c.getContext('2d').drawImage(img, 0, 0, c.width, c.height)
      URL.revokeObjectURL(url)
      resolve(c.toDataURL(file.type === 'image/png' ? 'image/png' : 'image/jpeg', 0.85))
    }
    img.onerror = () => { URL.revokeObjectURL(url); reject(new Error('Cannot read image')) }
    img.src = url
  })
}

const cardStyle = { background: 'var(--surface)', border: '1px solid var(--border)', borderRadius: 10, padding: 12 }
const blank = { title: '', body: '', pinned: false, images: [] }

function Editor({ initial, onSave, onCancel, onDelete, busy }) {
  const [n, setN] = useState(initial)
  const fileRef = useRef(null)
  const toast = useToast()

  async function addFiles(files) {
    try {
      const urls = await Promise.all([...files].filter((f) => f.type.startsWith('image/')).map(readImage))
      if (urls.length) setN((x) => ({ ...x, images: [...x.images, ...urls] }))
    } catch (e) { toast(e.message, 'error') }
  }

  const empty = !n.title.trim() && !n.body.trim() && n.images.length === 0

  return (
    <div style={{ flex: 1, display: 'flex', flexDirection: 'column', minHeight: 0 }}
      onPaste={(e) => { const f = [...e.clipboardData.files]; if (f.length) { e.preventDefault(); addFiles(f) } }}>
      <input className="input" placeholder="Title" value={n.title} autoFocus
        onChange={(e) => setN({ ...n, title: e.target.value })} />
      <textarea className="input" rows={5} placeholder="Take a note… (paste images here)" value={n.body}
        style={{ marginTop: 8, width: '100%', flex: 1, minHeight: 120, resize: 'none' }}
        onChange={(e) => setN({ ...n, body: e.target.value })} />
      <div className="flex gap-8" style={{ flexWrap: 'wrap', marginTop: 8 }}>
        {n.images.map((src, i) => (
          <div key={i} style={{ position: 'relative' }}>
            <img src={src} alt="" style={{ height: 90, borderRadius: 6 }} />
            <button className="btn btn-sm btn-icon btn-secondary" style={{ position: 'absolute', top: 2, right: 2 }}
              onClick={() => setN({ ...n, images: n.images.filter((_, j) => j !== i) })}><X /></button>
          </div>
        ))}
      </div>
      <div className="flex gap-6 items-center" style={{ marginTop: 10 }}>
        <input ref={fileRef} type="file" accept="image/*" multiple hidden
          onChange={(e) => { addFiles(e.target.files); e.target.value = '' }} />
        <button className="btn btn-ghost btn-sm" onClick={() => fileRef.current.click()}><ImageIcon /> Image</button>
        <button className="btn btn-ghost btn-sm" onClick={() => setN({ ...n, pinned: !n.pinned })}>
          {n.pinned ? <PinOff /> : <Pin />} {n.pinned ? 'Unpin' : 'Pin'}
        </button>
        <div style={{ flex: 1 }} />
        {onDelete && <button className="btn btn-danger btn-sm" onClick={onDelete}><Trash2 /> Delete</button>}
        <button className="btn btn-ghost btn-sm" onClick={onCancel}>Cancel</button>
        <button className="btn btn-primary btn-sm" disabled={busy || empty} onClick={() => onSave(n)}>Save</button>
      </div>
    </div>
  )
}

export default function Notes() {
  const [notes, setNotes] = useState(null)
  const [query, setQuery] = useState('')
  const [editing, setEditing] = useState(null) // null | 'new' | note id
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  useEffect(() => {
    notesApi.list().then((r) => setNotes(r.notes)).catch((e) => toast(e.message, 'error'))
  }, [toast])

  const shown = useMemo(() => {
    const q = query.trim().toLowerCase()
    if (!notes) return []
    return q ? notes.filter((n) => `${n.title}\n${n.body}`.toLowerCase().includes(q)) : notes
  }, [notes, query])

  const done = (r) => { setNotes(r.notes); setEditing(null) }
  const save = (id, n) => run(() => (id ? notesApi.update(id, n) : notesApi.add(n)), { onSuccess: done })
  const remove = (id) => {
    if (!confirm('Move this note to the trash?')) return
    run(() => notesApi.remove(id), { onSuccess: done })
  }

  const importRef = useRef(null)

  function exportNotes() {
    const data = JSON.stringify({ notes }, null, 2)
    const a = document.createElement('a')
    a.href = URL.createObjectURL(new Blob([data], { type: 'application/json' }))
    a.download = `notes-${new Date().toISOString().slice(0, 10)}.json`
    a.click()
    URL.revokeObjectURL(a.href)
  }

  // Adds notes from an export file; skips ones identical to an existing note.
  async function importNotes(file) {
    await run(async () => {
      const parsed = JSON.parse(await file.text())
      const list = Array.isArray(parsed) ? parsed : parsed.notes
      if (!Array.isArray(list)) throw new Error('Not a notes export file')
      const key = (n) => JSON.stringify([n.title || '', n.body || '', n.images || []])
      const seen = new Set(notes.map(key))
      let added = 0
      let r = { notes }
      for (const n of list) {
        if (seen.has(key(n))) continue
        seen.add(key(n))
        r = await notesApi.add({ title: n.title || '', body: n.body || '', pinned: !!n.pinned, images: n.images || [] })
        added++
      }
      toast(`Imported ${added} note${added === 1 ? '' : 's'}`, 'success')
      return r
    }, { onSuccess: (r) => setNotes(r.notes) })
  }

  if (!notes) return <Loading />

  return (
    <>
      <PageHeader title="Notes" subtitle="Text and images, searchable"
        actions={<>
          <input ref={importRef} type="file" accept="application/json,.json" hidden
            onChange={(e) => { const f = e.target.files[0]; e.target.value = ''; if (f) importNotes(f) }} />
          <button className="btn btn-ghost" disabled={busy} onClick={() => importRef.current.click()}><Upload /> Import</button>
          <button className="btn btn-ghost" disabled={!notes.length} onClick={exportNotes}><Download /> Export</button>
          <button className="btn btn-primary" onClick={() => setEditing('new')}>New note</button>
        </>} />
      <div className="flex gap-6 items-center" style={{ marginBottom: 12 }}>
        <Search size={16} />
        <input className="input" placeholder="Search notes" value={query} style={{ flex: 1 }}
          onChange={(e) => setQuery(e.target.value)} />
      </div>
      {editing && (
        <Dialog className="dialog-tall" title={editing === 'new' ? 'New note' : 'Edit note'} onClose={() => setEditing(null)}>
          <Editor initial={editing === 'new' ? blank : notes.find((x) => x.id === editing)} busy={busy}
            onCancel={() => setEditing(null)} onSave={(n) => save(editing === 'new' ? null : editing, n)}
            onDelete={editing === 'new' ? undefined : () => remove(editing)} />
        </Dialog>
      )}
      <div style={{ columnWidth: 260, columnGap: 12 }}>
        {shown.map((n) => (
          <div key={n.id} className="card" onClick={() => setEditing(n.id)}
            style={{ ...cardStyle, breakInside: 'avoid', marginBottom: 12, cursor: 'pointer' }}>
            {n.pinned && <Pin size={14} style={{ float: 'right' }} />}
            {n.title && <div style={{ fontWeight: 600, fontSize: 18, marginBottom: 6 }}>{n.title}</div>}
            {n.images.map((src, i) => (
              <img key={i} src={src} alt="" style={{ width: '100%', borderRadius: 6, marginBottom: 6 }} />
            ))}
            <div style={{ whiteSpace: 'pre-wrap', wordBreak: 'break-word' }}>{n.body}</div>
          </div>
        ))}
      </div>
      {shown.length === 0 && <div className="subtitle">{query ? 'No matching notes.' : 'No notes yet.'}</div>}
    </>
  )
}
