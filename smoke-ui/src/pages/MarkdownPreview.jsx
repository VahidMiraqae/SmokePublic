import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { CornerLeftUp, FileText, Folder, FolderOpen, X } from 'lucide-react'
import { markdownApi } from '../api.js'
import { renderMarkdown } from '../lib/markdown.js'
import { askConfirm } from '../lib/confirm.js'
import { useToast } from '../components/Toast.jsx'
import PageShell from '../components/PageShell.jsx'
import Loading from '../components/Loading.jsx'

const fileName = (p) => p.split(/[\\/]/).pop() || p

// Inline server-side picker: drives, folders to navigate into and .md files to open.
function FilePicker({ initialPath, onPick, onClose }) {
  const [listing, setListing] = useState(null)
  const [error, setError] = useState(null)

  const load = (path) => {
    setError(null)
    markdownApi.browse(path).then(setListing).catch((e) => setError(e.message))
  }
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => { load(initialPath || undefined) }, [])

  return (
    <div className="mt-8">
      <div className="flex gap-6 items-center">
        <button
          className="btn btn-secondary btn-icon"
          disabled={!listing?.path}
          title="Up one level"
          onClick={() => load(listing.parent || undefined)}
        >
          <CornerLeftUp />
        </button>
        <input className="input" style={{ flex: 1 }} readOnly value={listing?.path || '(drives)'} />
        <button className="btn btn-secondary btn-icon" title="Close" onClick={onClose}><X /></button>
      </div>
      {error && <p style={{ color: 'var(--danger)' }}>{error}</p>}
      <div className="folder-list">
        {listing?.directories.map((d) => (
          <button key={d.fullPath} className="folder-row" onClick={() => load(d.fullPath)}>
            <span className="folder-icon"><Folder /></span>
            <span>{d.name}</span>
          </button>
        ))}
        {listing?.files.map((f) => (
          <button key={f.fullPath} className="folder-row" onClick={() => onPick(f.fullPath)}>
            <span className="folder-icon"><FileText /></span>
            <span>{f.name}</span>
          </button>
        ))}
        {listing && listing.directories.length === 0 && listing.files.length === 0 && (
          <p className="text-secondary" style={{ padding: 8 }}>No folders or markdown files here.</p>
        )}
      </div>
    </div>
  )
}

export default function MarkdownPreview() {
  const toast = useToast()
  const [links, setLinks] = useState(null)
  const [active, setActive] = useState(null)
  const [text, setText] = useState('')
  const [dirty, setDirty] = useState(false)
  const [reading, setReading] = useState(false)
  const [saving, setSaving] = useState(false)
  const [newPath, setNewPath] = useState('')
  const [browsing, setBrowsing] = useState(false)
  const loadSeq = useRef(0)

  // A failed load falls back to the empty page instead of an endless spinner.
  useEffect(() => {
    markdownApi.links()
      .then((r) => setLinks(r.links))
      .catch((e) => { toast(e.message, 'error'); setLinks([]) })
  }, [toast])

  // Load the active file's content whenever it changes. A sequence guard drops
  // stale responses when tabs are switched quickly.
  useEffect(() => {
    if (!active) { setText(''); setDirty(false); return }
    const seq = ++loadSeq.current
    setReading(true)
    markdownApi.read(active)
      .then((r) => { if (seq === loadSeq.current) { setText(r.content ?? ''); setDirty(false) } })
      .catch((e) => { if (seq === loadSeq.current) { setText(''); toast(e.message, 'error') } })
      .finally(() => { if (seq === loadSeq.current) setReading(false) })
  }, [active, toast])

  // The editor buffer belongs to the active tab, so opening another file, switching
  // tabs or closing one drops unsaved edits - ask before discarding them.
  const confirmDiscard = useCallback(() => !dirty || askConfirm('Discard unsaved changes?', { action: 'Discard', danger: false }), [dirty])

  const open = useCallback(async (path) => {
    if (!path) return
    if (path !== active && !(await confirmDiscard())) return
    markdownApi.addLink(path)
      .then((r) => {
        setLinks(r.links)
        setActive(path)
        setNewPath('')
        setBrowsing(false)
      })
      .catch((e) => toast(e.message, 'error'))
  }, [active, confirmDiscard, toast])

  const close = useCallback(async (path) => {
    if (active === path && !(await confirmDiscard())) return
    markdownApi.removeLink(path)
      .then((r) => {
        setLinks(r.links)
        if (active === path) setActive(null)
      })
      .catch((e) => toast(e.message, 'error'))
  }, [active, confirmDiscard, toast])

  const switchTo = useCallback(async (path) => {
    if (path !== active && !(await confirmDiscard())) return
    setActive(path)
  }, [active, confirmDiscard])

  const save = useCallback(() => {
    if (!active || !dirty || saving) return
    setSaving(true)
    markdownApi.write(active, text)
      .then(() => { setDirty(false); toast('Saved ' + fileName(active)) })
      .catch((e) => toast(e.message, 'error'))
      .finally(() => setSaving(false))
  }, [active, dirty, saving, text, toast])

  // Ctrl/Cmd+S saves the open file.
  useEffect(() => {
    const onKeyDown = (event) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        save()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [save])

  const html = useMemo(() => renderMarkdown(text), [text])

  if (links === null) return <Loading label="files" />

  return (
    <PageShell title="Markdown Preview" subtitle="Open a markdown file, edit it and see the rendered preview.">
      <div className="section">
        <div className="flex gap-6">
          <input
            className="input"
            style={{ flex: 1 }}
            placeholder="Full path to a .md file"
            value={newPath}
            onChange={(e) => setNewPath(e.target.value)}
            onKeyDown={(e) => e.key === 'Enter' && newPath.trim() && open(newPath.trim())}
          />
          <button className="btn btn-secondary btn-icon" title="Browse" onClick={() => setBrowsing((b) => !b)}>
            <FolderOpen />
          </button>
          <button className="btn btn-primary" onClick={() => open(newPath.trim())} disabled={!newPath.trim()}>Open</button>
        </div>
        {browsing && (
          <FilePicker
            initialPath={active ? active.replace(/[\\/][^\\/]*$/, '') : undefined}
            onPick={open}
            onClose={() => setBrowsing(false)}
          />
        )}
        {links.length > 0 && (
          <div className="flex gap-6 wrap mt-8">
            {links.map((l) => (
              <span key={l} className="flex gap-6 items-center">
                <button
                  className={`btn btn-sm ${l === active ? 'btn-primary' : 'btn-secondary'}`}
                  title={l}
                  onClick={() => switchTo(l)}
                >
                  {fileName(l)}
                </button>
                <button className="btn btn-secondary btn-sm btn-icon" title="Close this tab" onClick={() => close(l)}><X /></button>
              </span>
            ))}
          </div>
        )}
      </div>

      {!active ? (
        <div className="section">
          <p className="text-secondary">Open a markdown file to preview and edit it. Use “Browse” to pick one, or paste a full path above.</p>
        </div>
      ) : reading ? (
        <Loading label="file" />
      ) : (
        <div className="section">
          <div className="markdown-split">
            <div className="markdown-pane">
              <textarea
                className="markdown-editor"
                value={text}
                onChange={(e) => { setText(e.target.value); setDirty(true) }}
                spellCheck={false}
                aria-label={`Markdown source for ${fileName(active)}`}
              />
            </div>
            <div className="markdown-pane markdown-preview">
              {/* renderMarkdown escapes all document content, so this is safe. */}
              <div className="markdown-body" dangerouslySetInnerHTML={{ __html: html }} />
            </div>
          </div>
          <div className="flex gap-6 items-center mt-8">
            <button className="btn btn-primary" onClick={save} disabled={!dirty || saving}>
              {saving ? 'Saving…' : 'Save'}
            </button>
            <span className="text-secondary">{dirty ? 'Unsaved changes' : 'Saved'}</span>
          </div>
        </div>
      )}
    </PageShell>
  )
}
