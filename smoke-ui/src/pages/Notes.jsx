import { useDeferredValue, useEffect, useMemo, useRef, useState } from 'react'
import { Image as ImageIcon, Pin, PinOff, Plus, StickyNote, Trash2, X, Search, Download, Upload } from 'lucide-react'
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

const blank = { title: '', body: '', pinned: false, images: [] }

// The editor is a bare writing surface: borderless title and body, images
// inline, and one toolbar with icon tools and the single primary action.
function Editor({ initial, onSave, onDelete, busy }) {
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
    <div className="note-editor"
      onPaste={(e) => { const f = [...e.clipboardData.files]; if (f.length) { e.preventDefault(); addFiles(f) } }}>
      <input className="note-title-input" placeholder="Title" aria-label="Title" value={n.title} autoFocus
        onChange={(e) => setN({ ...n, title: e.target.value })} />
      <textarea className="note-body-input" placeholder="Write, or paste an image" aria-label="Note text" value={n.body}
        onChange={(e) => setN({ ...n, body: e.target.value })} />
      {n.images.length > 0 && (
        <div className="note-images">
          {n.images.map((src, i) => (
            <div key={i} className="note-image-tile">
              <img src={src} alt="" />
              <button className="btn btn-secondary btn-sm btn-icon" title="Remove image" aria-label="Remove image"
                onClick={() => setN({ ...n, images: n.images.filter((_, j) => j !== i) })}><X /></button>
            </div>
          ))}
        </div>
      )}
      <div className="note-editor-bar">
        <input ref={fileRef} type="file" accept="image/*" multiple hidden
          onChange={(e) => { addFiles(e.target.files); e.target.value = '' }} />
        <button className="btn btn-ghost btn-icon" title="Add image" aria-label="Add image" onClick={() => fileRef.current.click()}><ImageIcon /></button>
        <button className="btn btn-ghost btn-icon" title={n.pinned ? 'Unpin' : 'Pin'} aria-label={n.pinned ? 'Unpin' : 'Pin'}
          onClick={() => setN({ ...n, pinned: !n.pinned })}>
          {n.pinned ? <PinOff /> : <Pin />}
        </button>
        <div style={{ flex: 1 }} />
        {onDelete && (
          <button className="btn btn-ghost btn-icon btn-danger" title="Delete" aria-label="Delete note" onClick={onDelete}><Trash2 /></button>
        )}
        <button className="btn btn-primary" disabled={busy || empty} onClick={() => onSave(n)}>Save</button>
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

  // Lowercased once per notes change, not once per keystroke; the query is deferred so typing stays responsive.
  const lowered = useMemo(
    () => (notes ?? []).map((n) => ({ note: n, text: `${n.title}\n${n.body}`.toLowerCase() })),
    [notes],
  )
  const deferredQuery = useDeferredValue(query)
  const shown = useMemo(() => {
    const q = deferredQuery.trim().toLowerCase()
    if (!notes) return []
    return q ? lowered.filter((e) => e.text.includes(q)).map((e) => e.note) : notes
  }, [notes, lowered, deferredQuery])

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
      <PageHeader title="Notes"
        actions={<>
          <input ref={importRef} type="file" accept="application/json,.json" hidden
            onChange={(e) => { const f = e.target.files[0]; e.target.value = ''; if (f) importNotes(f) }} />
          <button className="btn btn-ghost btn-icon" title="Import notes" aria-label="Import notes" disabled={busy}
            onClick={() => importRef.current.click()}><Upload /></button>
          <button className="btn btn-ghost btn-icon" title="Export notes" aria-label="Export notes" disabled={!notes.length}
            onClick={exportNotes}><Download /></button>
          <button className="btn btn-primary" onClick={() => setEditing('new')}><Plus /> New note</button>
        </>} />
      <div className="note-search">
        <Search size={16} />
        <input className="input" placeholder="Search" aria-label="Search notes" value={query}
          onChange={(e) => setQuery(e.target.value)} />
      </div>
      {editing && (
        <Dialog className="dialog-note" title={editing === 'new' ? 'New note' : 'Edit note'} onClose={() => setEditing(null)}>
          <Editor initial={editing === 'new' ? blank : notes.find((x) => x.id === editing)} busy={busy}
            onSave={(n) => save(editing === 'new' ? null : editing, n)}
            onDelete={editing === 'new' ? undefined : () => remove(editing)} />
        </Dialog>
      )}
      {shown.length === 0
        ? (
          <div className="note-empty">
            <StickyNote aria-hidden="true" />
            <div>{query ? 'No matching notes' : 'No notes yet'}</div>
          </div>
        )
        : (
          <div className="note-grid">
            {shown.map((n) => (
              <div key={n.id} className="note-card" role="button" tabIndex={0}
                onClick={() => setEditing(n.id)}
                onKeyDown={(e) => { if (e.key === 'Enter') setEditing(n.id) }}>
                {(n.pinned || n.title) && (
                  <div className="note-card-head">
                    {n.pinned && <Pin aria-label="Pinned" />}
                    {n.title && <span className="note-card-title">{n.title}</span>}
                  </div>
                )}
                {n.images[0] && <img className="note-card-cover" src={n.images[0]} alt="" />}
                {n.images.length > 1 && <div className="note-card-count">+{n.images.length - 1} more</div>}
                {n.body && <div className="note-card-body">{n.body}</div>}
              </div>
            ))}
          </div>
        )}
    </>
  )
}
