import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { FileText, FolderOpen } from 'lucide-react'
import { markdownApi } from '../api.js'
import { renderMarkdown } from '../lib/markdown.js'
import { askConfirm } from '../lib/confirm.js'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { useToast } from '../components/Toast.jsx'
import PageShell from '../components/PageShell.jsx'
import PagePending from '../components/PagePending.jsx'
import EmptyState from '../components/EmptyState.jsx'
import ErrorText from '../components/ErrorText.jsx'
import Loading from '../components/Loading.jsx'
import OpenFileDialog, { FileTabs, fileName, folderOf, openedAs } from '../components/OpenFile.jsx'

export default function MarkdownPreview() {
  const toast = useToast()
  const [links, setLinks] = useState(null)
  const [linksError, setLinksError] = useState('')
  const [active, setActive] = useState(null)
  // The text on screen, together with the file it came from: a save never writes the text of one file into another.
  // Null while the file is read, and when it could not be: an empty editor could be saved over the file.
  const [doc, setDoc] = useState(null) // { path, text, saved }
  const [readError, setReadError] = useState('')
  const [picking, setPicking] = useState(false)
  const { busy: opening, run: runOpen } = useAsyncAction(toast)
  const { busy: saving, run: runSave } = useAsyncAction(toast)
  const latest = useRef(0)

  const loadLinks = useCallback(() => markdownApi.links()
    .then((r) => { setLinks(r.links); setLinksError(''); setActive((a) => a ?? r.links[0] ?? null) })
    .catch((e) => setLinksError(e.message)), [])
  useEffect(() => { loadLinks() }, [loadLinks])

  // An answer for a file that is no longer the active one is dropped.
  const read = useCallback((path) => {
    const mine = ++latest.current
    setDoc(null)
    setReadError('')
    if (!path) return
    markdownApi.read(path)
      .then((r) => { if (mine === latest.current) setDoc({ path, text: r.content ?? '', saved: r.content ?? '' }) })
      .catch((e) => { if (mine === latest.current) setReadError(e.message) })
  }, [])
  useEffect(() => { read(active) }, [active, read])

  const dirty = !!doc && doc.text !== doc.saved

  // The editor holds one file, so opening another, switching tabs or closing one drops unsaved edits: ask first.
  const confirmDiscard = () => !dirty || askConfirm(`Discard your changes to ${fileName(doc.path)}?`, { action: 'Discard' })

  const open = async (path) => {
    if (!(await confirmDiscard())) return
    await runOpen(() => markdownApi.addLink(path), {
      onSuccess: (r) => { setActive(openedAs(links, r.links, path) ?? r.links[0] ?? null); setLinks(r.links); setPicking(false) },
    })
  }

  const close = async (path) => {
    if (active === path && !(await confirmDiscard())) return
    await runOpen(() => markdownApi.removeLink(path), {
      onSuccess: (r) => { setLinks(r.links); if (active === path) setActive(r.links[0] ?? null) },
    })
  }

  const switchTo = async (path) => {
    if (path !== active && (await confirmDiscard())) setActive(path)
  }

  const save = () => {
    if (!dirty) return
    const { path, text } = doc
    runSave(() => markdownApi.write(path, text), {
      onSuccess: () => {
        // What was typed while it was being saved is still unsaved.
        setDoc((d) => (d?.path === path ? { ...d, saved: text } : d))
        toast(`Saved ${fileName(path)}`, 'success')
      },
    })
  }

  // Ctrl/Cmd+S saves the open file.
  const saveRef = useRef(save)
  useEffect(() => { saveRef.current = save })
  useEffect(() => {
    const onKeyDown = (event) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
        event.preventDefault()
        saveRef.current()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [])

  const text = doc?.text ?? ''
  const html = useMemo(() => renderMarkdown(text), [text])

  if (links === null) return <PagePending title="Markdown" label="your files" error={linksError} onRetry={loadLinks} />

  return (
    <PageShell title="Markdown" subtitle="Edit a Markdown file and see how it looks. Ctrl+S saves." fill
      status={dirty && 'Not saved'}
      nav={links.length > 0 && <FileTabs files={links} active={active} onSelect={switchTo} onClose={close} />}
      actions={
        <>
          <button className="btn btn-secondary" onClick={() => setPicking(true)}><FolderOpen /> Open</button>
          {doc && <button className="btn btn-primary" onClick={save} disabled={!dirty || saving} title="Ctrl+S">Save</button>}
        </>
      }>
      <ErrorText message={readError} onRetry={() => read(active)} />
      {!active && <EmptyState icon={FileText} title="No file open" action={<button className="btn btn-primary" onClick={() => setPicking(true)}>Open a file</button>} />}
      {active && !doc && !readError && <Loading label="file" />}
      {doc && (
        <div className="duo-frame">
          <div className="duo even">
            <section className="pane" aria-label="Text">
              <textarea className="pane-editor" value={doc.text} spellCheck={false} aria-label={`Text of ${fileName(doc.path)}`}
                onChange={(e) => setDoc({ ...doc, text: e.target.value })} />
            </section>
            <section className="pane" aria-label="Preview">
              {/* renderMarkdown escapes all document content, so this is safe. */}
              <div className="pane-scroll markdown-body" dangerouslySetInnerHTML={{ __html: html }} />
            </section>
          </div>
        </div>
      )}

      {picking && (
        <OpenFileDialog title="Open a Markdown file" browse={markdownApi.browse} initialPath={folderOf(active)} busy={opening}
          onPick={open} onClose={() => setPicking(false)} />
      )}
    </PageShell>
  )
}
