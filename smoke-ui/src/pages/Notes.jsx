import { useDeferredValue, useEffect, useMemo, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Image as ImageIcon, MoreVertical, Pin, PinOff, Plus, StickyNote, Trash2, X, Download, Upload } from 'lucide-react'
import { notesApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import PageShell from '../components/PageShell.jsx'
import Dialog from '../components/Dialog.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import MenuPopup, { useMenu } from '../components/MenuPopup.jsx'
import EmptyState from '../components/EmptyState.jsx'
import Loading from '../components/Loading.jsx'
import PagePending from '../components/PagePending.jsx'
import SearchField from '../components/SearchField.jsx'
import { useResource } from '../lib/useResource.js'
import { clickable } from '../lib/clickable.js'
import { askConfirm } from '../lib/confirm.js'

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

// A list row is the note's text plus imageCount, never the image data.
const toSummary = ({ images, ...n }) => ({ ...n, imageCount: images?.length ?? n.imageCount ?? 0 })
const newestFirst = (a, b) => (b.pinned - a.pinned) || (b.updatedUtc > a.updatedUtc) - (b.updatedUtc < a.updatedUtc)
function mergeNote(list, note) {
  const s = toSummary(note)
  return [...list.filter((x) => x.id !== s.id), s].sort(newestFirst)
}

// What the item menus call this note: its title, or the start of its text when it has none.
const noteTitle = (n) => (n.title || '').trim() || (n.body || '').trim().slice(0, 60) || 'Note'

// The editor is a bare writing surface: borderless title and body, images
// inline, and one toolbar with icon tools and the single primary action.
// A note another machine shared read-only opens the same way, with nothing to change.
// `changed` is a ref the dialog reads before it closes, so a note that was written but not saved is not lost to Esc.
function Editor({ initial, onSave, onDelete, busy, changed }) {
  const [n, setN] = useState(initial)
  useEffect(() => {
    changed.current = n !== initial
    return () => { changed.current = false }
  }, [n, initial, changed])
  const fileRef = useRef(null)
  const toast = useToast()
  const readOnly = !!initial.readOnly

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
      <input className="note-title-input" placeholder="Title" aria-label="Title" value={n.title} readOnly={readOnly} autoFocus
        onChange={(e) => setN({ ...n, title: e.target.value })} />
      <textarea className="note-body-input" placeholder="Write, or paste an image" aria-label="Note text" value={n.body}
        readOnly={readOnly} onChange={(e) => setN({ ...n, body: e.target.value })} />
      {n.images.length > 0 && (
        <div className="note-images">
          {n.images.map((src, i) => (
            <div key={i} className="note-image-tile">
              <img src={src} alt="" />
              {!readOnly && (
                <button className="btn btn-secondary btn-sm btn-icon" title="Remove image" aria-label="Remove image"
                  onClick={() => setN({ ...n, images: n.images.filter((_, j) => j !== i) })}><X /></button>
              )}
            </div>
          ))}
        </div>
      )}
      <div className="note-editor-bar">
        {!readOnly && (
          <input ref={fileRef} type="file" accept="image/*" multiple hidden
            onChange={(e) => { addFiles(e.target.files); e.target.value = '' }} />
        )}
        {!readOnly && (
          <button className="btn btn-ghost btn-icon" title="Add image" aria-label="Add image" onClick={() => fileRef.current.click()}><ImageIcon /></button>
        )}
        {!readOnly && (
          <button className="btn btn-ghost btn-icon" title={n.pinned ? 'Unpin' : 'Pin'} aria-label={n.pinned ? 'Unpin' : 'Pin'}
            onClick={() => setN({ ...n, pinned: !n.pinned })}>
            {n.pinned ? <PinOff /> : <Pin />}
          </button>
        )}
        <div style={{ flex: 1 }} />
        {readOnly && <span className="text-secondary">Shared read-only</span>}
        {onDelete && !readOnly && (
          <button className="btn btn-ghost btn-icon btn-danger" title="Delete" aria-label="Delete note" onClick={onDelete}><Trash2 /></button>
        )}
        {!readOnly && (
          <button className="btn btn-primary" disabled={busy || empty} onClick={() => onSave(n)}>Save</button>
        )}
      </div>
    </div>
  )
}

export default function Notes() {
  const { data: notes, setData: setNotes, error, reload } = useResource(() => notesApi.list().then((r) => r.notes))
  const notesRef = useRef(notes)
  useEffect(() => { notesRef.current = notes })
  const changed = useRef(false)
  const [query, setQuery] = useState('')
  const [editing, setEditing] = useState(null) // null | 'new' | note id
  const [full, setFull] = useState(null) // the opened note, with images
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const menu = useMenu()

  // Home leads here with the note to open, or 'new'. The address is cleaned, so going back does not open it again.
  const [params, setParams] = useSearchParams()
  const asked = params.get('open')
  useEffect(() => {
    if (!asked) return
    setEditing(asked)
    setParams((p) => { p.delete('open'); return p }, { replace: true })
  }, [asked, setParams])

  // The list has no images; the editor loads the note in full when it opens.
  useEffect(() => {
    if (!editing || editing === 'new') return
    let stale = false
    setFull(null) // drop the previously opened note so the editor never shows or saves stale text
    notesApi.get(editing)
      .then((r) => { if (!stale) setFull(r.note) })
      .catch((e) => { if (!stale) { toast(e.message, 'error'); setEditing(null) } })
    return () => { stale = true }
  }, [editing, toast])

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

  // Save and delete return only the changed note (or its id); the list is merged, not replaced.
  const saved = (r) => { setNotes(mergeNote(notesRef.current, r.note)); setEditing(null) }
  const save = (id, n) => run(() => (id ? notesApi.update(id, n) : notesApi.add(n)), { onSuccess: saved })
  const remove = async (id) => {
    if (!(await askConfirm('Move this note to the trash?', { action: 'Move to trash' }))) return
    run(() => notesApi.remove(id), {
      onSuccess: (r) => { setNotes(notesRef.current.filter((x) => x.id !== r.id)); setEditing(null) },
    })
  }

  const importRef = useRef(null)

  // The list has no images, so export fetches each note in full.
  async function exportNotes() {
    await run(async () => {
      const all = await Promise.all(notes.map((n) => notesApi.get(n.id).then((r) => r.note)))
      const data = JSON.stringify({ notes: all }, null, 2)
      const a = document.createElement('a')
      a.href = URL.createObjectURL(new Blob([data], { type: 'application/json' }))
      a.download = `notes-${new Date().toISOString().slice(0, 10)}.json`
      a.click()
      URL.revokeObjectURL(a.href)
    })
  }

  // Adds notes from an export file; skips ones identical to an existing note. Existing notes carry no images,
  // so a full note is fetched only when its title, body and image count already match.
  async function importNotes(file) {
    await run(async () => {
      const parsed = JSON.parse(await file.text())
      const list = Array.isArray(parsed) ? parsed : parsed.notes
      if (!Array.isArray(list)) throw new Error('Not a notes export file')
      const textKey = (n) => JSON.stringify([n.title || '', n.body || ''])
      const fullKey = (n) => JSON.stringify([n.title || '', n.body || '', n.images || []])
      const byText = new Map()
      const remember = (n) => byText.set(textKey(n), [...(byText.get(textKey(n)) ?? []), n])
      notes.forEach(remember)
      const added = []
      for (const n of list) {
        const images = n.images || []
        let dup = false
        for (const e of byText.get(textKey(n)) ?? []) {
          const count = e.images ? e.images.length : e.imageCount
          if (count !== images.length) continue
          const existing = e.images ? e : (await notesApi.get(e.id)).note
          if (fullKey(existing) === fullKey({ ...n, images })) { dup = true; break }
        }
        if (dup) continue
        const r = await notesApi.add({ title: n.title || '', body: n.body || '', pinned: !!n.pinned, images })
        added.push(r.note)
        remember(r.note)
      }
      toast(`Imported ${added.length} note${added.length === 1 ? '' : 's'}`, 'success')
      return added
    }, { onSuccess: (added) => setNotes(added.reduce(mergeNote, notesRef.current)) })
  }

  if (!notes) return <PagePending title="Notes" label="notes" error={error} onRetry={reload} />
  const add = <button className="btn btn-primary" onClick={() => setEditing('new')}><Plus /> New note</button>

  return (
      <PageShell title="Notes"
        nav={notes.length > 0 && <SearchField value={query} onChange={setQuery} label="Search notes" />}
        actions={<>
          <input ref={importRef} type="file" accept="application/json,.json" hidden
            onChange={(e) => { const f = e.target.files[0]; e.target.value = ''; if (f) importNotes(f) }} />
          {notes.length > 0 && add}
          <button ref={menu.anchorRef} className="btn btn-ghost btn-icon" title="More" aria-label="More" aria-expanded={!!menu.at}
            onClick={menu.toggle}><MoreVertical /></button>
          {menu.at && (
            <MenuPopup at={menu.at} onClose={menu.close}>
              <button role="menuitem" className="menu-item" disabled={busy}
                onClick={() => { menu.close(); importRef.current.click() }}><Upload /> Import notes</button>
              <button role="menuitem" className="menu-item" disabled={busy || !notes.length}
                onClick={() => { menu.close(); exportNotes() }}><Download /> Export notes</button>
            </MenuPopup>
          )}
        </>}>
      {editing && (
        <Dialog className="dialog-note" title={editing === 'new' ? 'New note' : (full?.readOnly ? 'Note (read-only)' : 'Edit note')} guard={() => changed.current} onClose={() => setEditing(null)}>
          {editing === 'new' || full?.id === editing
            ? <Editor initial={editing === 'new' ? blank : full} busy={busy} changed={changed}
              onSave={(n) => save(editing === 'new' ? null : editing, n)}
              onDelete={editing === 'new' || full?.readOnly ? undefined : () => remove(editing)} />
            : <Loading />}
        </Dialog>
      )}
      {shown.length === 0
        ? (
          query
            ? <EmptyState title="No matching notes" />
            : <EmptyState icon={StickyNote} title="No notes yet" action={add}>Write something down, or paste an image into a new note.</EmptyState>
        )
        : (
          <div className="note-grid">
            {shown.map((n) => (
              <div key={n.id} className={`note-card${n.title || n.pinned || n.readOnly || n.sharedFrom || n.imageCount ? '' : ' untitled'}`} data-item {...clickable(() => setEditing(n.id))}>
                <div className="note-card-head">
                  {n.pinned && <Pin aria-label="Pinned" />}
                  {n.readOnly && <span className="shared-tag" title="Another machine shared this read-only">read-only</span>}
                  {n.sharedFrom && <span className="shared-tag" title={`This came from ${n.sharedFrom}`}>from {n.sharedFrom}</span>}
                  {n.title && <span className="note-card-title">{n.title}</span>}
                  <span style={{ flex: 1 }} />
                  <ItemMenu item={{ kind: 'note', id: n.id, title: noteTitle(n) }}
                    onChanged={reload}
                    // A note another machine shared read-only cannot be deleted here either.
                    onDelete={n.readOnly ? undefined : () => remove(n.id)} />
                </div>
                {n.imageCount > 0 && <img className="note-card-cover" src={notesApi.imageUrl(n.id, 0)} alt="" loading="lazy" />}
                {n.imageCount > 1 && <div className="note-card-count">+{n.imageCount - 1} more</div>}
                {n.body && <div className="note-card-body">{n.body}</div>}
              </div>
            ))}
          </div>
        )}
      </PageShell>
  )
}
