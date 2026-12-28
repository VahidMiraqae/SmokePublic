import { useEffect, useRef, useState } from 'react'
import { CornerLeftUp, FileText, Folder, X } from 'lucide-react'
import Dialog from './Dialog.jsx'
import ErrorText from './ErrorText.jsx'
import Loading from './Loading.jsx'

export const fileName = (path) => path.split(/[\\/]/).pop() || path
export const folderOf = (path) => (path ? path.replace(/[\\/][^\\/]*$/, '') : undefined)

// The entry a file got in the list of open files. The server writes the path its own way, and two files can have the
// same name, so a file that was not in the list before is recognized by being new.
export function openedAs(before, after, path) {
  const same = (l) => l.toLowerCase() === path.trim().replace(/\//g, '\\').toLowerCase()
  return after.find((l) => !before.includes(l)) ?? after.find(same) ?? null
}

// The open files as tabs, for the title row of a page.
export function FileTabs({ files, active, onSelect, onClose }) {
  return (
    <div className="doc-tabs">
      {files.map((f) => (
        <span key={f} className={`doc-tab${f === active ? ' active' : ''}`} title={f}>
          <button aria-pressed={f === active} onClick={() => onSelect(f)}>{fileName(f)}</button>
          <button className="doc-tab-close" title="Close" aria-label={`Close ${fileName(f)}`} onClick={() => onClose(f)}><X /></button>
        </span>
      ))}
    </div>
  )
}

// Picks a file on the computer Smoke runs on: walk through the folders, or paste a path. `browse(path)` answers
// { path, parent, directories, files }; `onPick` opens the file, and the caller closes the dialog once that worked.
export default function OpenFileDialog({ title, browse, initialPath, busy, onPick, onClose }) {
  const [listing, setListing] = useState(null)
  const [error, setError] = useState('')
  const [text, setText] = useState('')
  const latest = useRef(0)

  const load = (path) => {
    const mine = ++latest.current
    setError('')
    return browse(path)
      .then((r) => { if (mine === latest.current) { setListing(r); setText(r.path || '') } })
      .catch((e) => { if (mine === latest.current) setError(e.message) })
  }
  // The folder of the last file may be gone; the drives always work.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => { browse(initialPath).then((r) => { setListing(r); setText(r.path || '') }).catch(() => load(undefined)) }, [])

  const typed = text.trim().replace(/^"(.*)"$/, '$1')
  const isFile = /\.[^\\/.]+$/.test(typed) && typed !== listing?.path
  const go = () => { if (typed) { if (isFile) onPick(typed); else load(typed) } }

  return (
    <Dialog title={title} onClose={onClose}
      footer={
        <>
          <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
          <button className="btn btn-primary" onClick={go} disabled={!isFile || busy}>Open</button>
        </>
      }>
      <div className="input-row">
        <button className="btn btn-secondary btn-icon" disabled={!listing?.path} title="Up one level" aria-label="Up one level" onClick={() => load(listing.parent || undefined)}><CornerLeftUp /></button>
        <input className="grow" value={text} placeholder="Path of a file or folder" aria-label="Path of a file or folder" spellCheck={false} autoFocus
          onFocus={(e) => e.target.select()} onChange={(e) => setText(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); go() } }} />
      </div>
      <ErrorText message={error} className="mt-8" />
      <div className="folder-list mt-8">
        {!listing && !error && <Loading label="folders" />}
        {listing?.directories.map((d) => (
          <button key={d.fullPath} className="folder-row" onClick={() => load(d.fullPath)}>
            <span className="folder-icon"><Folder /></span><span>{d.name}</span>
          </button>
        ))}
        {listing?.files.map((f) => (
          <button key={f.fullPath} className="folder-row" onClick={() => onPick(f.fullPath)} disabled={busy}>
            <span className="folder-icon"><FileText /></span><span>{f.name}</span>
          </button>
        ))}
        {listing && listing.directories.length + listing.files.length === 0 && <span className="text-secondary">Nothing to open here</span>}
      </div>
    </Dialog>
  )
}
