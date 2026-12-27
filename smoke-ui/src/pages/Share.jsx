import { useEffect, useMemo, useRef, useState } from 'react'
import {
  AlertCircle, ArrowUp, ArrowUpRight, CheckCircle2, ChevronDown, ChevronUp, Copy, Download,
  File as FileIcon, Folder, FolderOpen, FolderPlus, Link2, Pencil, RefreshCw, Trash2, Upload, X,
} from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import ListRow from '../components/ListRow.jsx'
import Loading from '../components/Loading.jsx'
import PagePending from '../components/PagePending.jsx'
import ErrorText from '../components/ErrorText.jsx'
import { usePrompt } from '../components/PromptDialog.jsx'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { fmtDateTime } from '../lib/dateFmt.js'
import { shareApi, shareUpload } from '../api.js'
import { askConfirm } from '../lib/confirm.js'

// LAN file sharing. Uploads land in %LocalAppData%\Smoke\Share\<id>; a second listener on
// port 5254 shows the same folder tree to anyone on the network who has the link.

function bytes(n) {
  if (n === null || n === undefined) return ''
  const u = ['B', 'KB', 'MB', 'GB', 'TB']
  let i = 0
  while (n >= 1024 && i < u.length - 1) { n /= 1024; i++ }
  return (i === 0 ? n : n.toFixed(n >= 10 ? 0 : 1)) + ' ' + u[i]
}

const plural = (n, word) => `${n} ${word}${n === 1 ? '' : 's'}`
const parentOf = (p) => (p.includes('/') ? p.slice(0, p.lastIndexOf('/')) : '')
const baseName = (p) => p.slice(p.lastIndexOf('/') + 1)
const isFileDrag = (e) => Array.from(e.dataTransfer?.types || []).includes('Files')
// The address visitors use: the LAN address when there is one, this machine's otherwise.
const linkFor = (state, share) => (state.links[0] ?? state.localUrl) + share.path

// Dropped items keep the folder they came from, so a dropped folder arrives with its tree.
async function droppedItems(list) {
  const out = []
  const fileOf = (entry) => new Promise((resolve, reject) => entry.file(resolve, reject))
  const readAll = (reader) => new Promise((resolve, reject) => reader.readEntries(resolve, reject))
  async function walk(entry, prefix) {
    if (entry.isFile) {
      try { out.push({ file: await fileOf(entry), rel: prefix + entry.name }) } catch { /* unreadable entry */ }
    } else if (entry.isDirectory) {
      const reader = entry.createReader()
      let batch
      do {
        batch = await readAll(reader)
        for (const child of batch) await walk(child, `${prefix}${entry.name}/`)
      } while (batch.length)
    }
  }
  for (const entry of list) await walk(entry, '')
  return out
}

export default function Share() {
  const toast = useToast()
  const ask = usePrompt()
  const { busy, run } = useAsyncAction(toast)
  const [state, setState] = useState(null)
  const [loadError, setLoadError] = useState('')
  const [openId, setOpenId] = useState(null)

  const load = () => shareApi.state().then((r) => { setState(r); setLoadError('') }).catch((e) => { setLoadError(e.message); if (state) toast(e.message, 'error') })
  useEffect(() => { load() }, []) // eslint-disable-line react-hooks/exhaustive-deps

  const open = state?.shares?.find((s) => s.id === openId) || null

  const copy = (url, what = 'Link') =>
    navigator.clipboard.writeText(url)
      .then(() => toast(`${what} copied.`, 'success'))
      .catch((e) => toast(`Could not copy: ${e.message}`, 'error'))

  // Create and rename reply with the one share only, so the page reloads the full state instead.
  const createShare = async () => {
    const name = await ask('Name (shown at the top of the page)', 'New share', { action: 'Create' })
    if (name === null) return
    run(() => shareApi.create(name.trim()), {
      onSuccess: (r) => { load(); setOpenId(r.share.id); toast('Share created.', 'success') },
    })
  }

  const renameShare = async (share) => {
    const name = (await ask('Name', `Rename "${share.name}"`, { action: 'Rename', initial: share.name }))?.trim()
    if (!name || name === share.name) return
    run(() => shareApi.rename(share.id, name), { onSuccess: () => load() })
  }

  const deleteShare = async (share) => {
    if (!(await askConfirm(`Delete "${share.name}" and its ${share.files} uploaded file(s)? This cannot be undone.`, { action: 'Delete share' }))) return
    run(() => shareApi.remove(share.id), {
      onSuccess: (r) => { setState(r); if (openId === share.id) setOpenId(null) },
    })
  }

  const setServer = (on) => run(() => shareApi.setServer(on), { onSuccess: setState })

  if (!state) return <PagePending title="Share" label="your shares" error={loadError} onRetry={load} />

  const addresses = state.addresses || []

  return (
    <PageShell
      title="Share"
      subtitle="Upload files here, then open the link from any machine on this network. Only the shares you create are reachable; the rest of Smoke stays on this machine."
      actions={
        <>
          <div className="segmented">
            <button className={`segmented-item${state.on ? ' active' : ''}`} disabled={busy} onClick={() => setServer(true)}>Sharing on</button>
            <button className={`segmented-item${!state.on ? ' active' : ''}`} disabled={busy} onClick={() => setServer(false)}>Off</button>
          </div>
          <button className="btn btn-primary" disabled={busy} onClick={createShare}><FolderPlus /> New share</button>
        </>
      }
    >

      {state.error && <div style={{ margin: '12px 0' }}><ErrorText message={state.error} /></div>}
      {state.on && !state.running && !state.error && (
        <div className="text-secondary" style={{ marginTop: 12 }}>
          Sharing is on but the listener is not running. <button className="btn btn-sm btn-secondary" disabled={busy} onClick={() => setServer(false)}>Turn off</button>
        </div>
      )}
      {!state.running && (
        <div className="text-secondary" style={{ marginTop: 12 }}>
          Sharing is off, so links do not open yet. Turn it on, or create a share.
        </div>
      )}

      <div className="section">
        <div className="flex-between items-center">
          <strong>Shares</strong>
          {state.running && (
            <span className="text-secondary">port {state.port} · this machine: {addresses.join(' · ') || 'no network address found'}</span>
          )}
        </div>

        {state.shares.length === 0 ? (
          <div className="text-secondary" style={{ padding: '14px 0' }}>
            No shares yet. Create one, then drop files into it.
          </div>
        ) : (
          <div className="list" style={{ marginTop: 10 }}>
            {state.shares.map((s) => (
              <ListRow
                key={s.id}
                selected={s.id === openId}
                actionsAlways
                onClick={() => setOpenId(s.id)}
                leading={
                  <div style={{ minWidth: 0 }}>
                    <div className="list-title" style={{ fontWeight: 500 }}>{s.name}</div>
                    <div className="list-sub">{s.files} {s.files === 1 ? 'file' : 'files'} · {bytes(s.bytes)}</div>
                  </div>
                }
                actions={
                  <>
                    <button className="btn btn-sm btn-ghost" title="Open the folder" onClick={() => setOpenId(s.id)}><FolderOpen /></button>
                    <button className="btn btn-sm btn-ghost" title="Copy the link to send" onClick={() => copy(linkFor(state, s))}><Link2 /></button>
                    <button className="btn btn-sm btn-ghost" title="Rename" onClick={() => renameShare(s)}><Pencil /></button>
                    <button className="btn btn-sm btn-ghost btn-danger" title="Delete share" onClick={() => deleteShare(s)}><Trash2 /></button>
                  </>
                }
              />
            ))}
          </div>
        )}
      </div>

      {open && (
        <Browser
          key={open.id}
          share={open}
          state={state}
          toast={toast}
          onCopy={copy}
          onChanged={load}
        />
      )}
    </PageShell>
  )
}

function Browser({ share, state, toast, onCopy, onChanged }) {
  const { busy, run } = useAsyncAction(toast)
  const [path, setPath] = useState('')
  const [entries, setEntries] = useState(null)
  const [filter, setFilter] = useState('')
  const [sort, setSort] = useState({ key: 'name', dir: 'asc' })
  const [selected, setSelected] = useState([])
  const [menu, setMenu] = useState(null)
  const [renaming, setRenaming] = useState(null)
  const [upload, setUpload] = useState(null)
  const [dragOver, setDragOver] = useState(false)
  const fileInput = useRef(null)
  const folderInput = useRef(null)
  const surface = useRef(null)
  const pathRef = useRef('')
  const requestNo = useRef(0)
  const dragDepth = useRef(0)
  const anchor = useRef(null)
  const renameRef = useRef(null)
  const uploadQueue = useRef(Promise.resolve())
  const uploadsPending = useRef(0)
  const uploadAbort = useRef(null)

  // webkitdirectory is not a prop React knows about, so it is set on the element directly.
  useEffect(() => {
    const el = folderInput.current
    if (!el) return
    el.setAttribute('webkitdirectory', '')
    el.setAttribute('directory', '')
  }, [])

  // A file dropped anywhere else on the page must not make the browser open it instead.
  useEffect(() => {
    const stop = (e) => { if (isFileDrag(e)) e.preventDefault() }
    window.addEventListener('dragover', stop)
    window.addEventListener('drop', stop)
    return () => {
      window.removeEventListener('dragover', stop)
      window.removeEventListener('drop', stop)
    }
  }, [])

  // Escape closes the context menu.
  useEffect(() => {
    if (!menu) return undefined
    const close = (e) => { if (e.key === 'Escape') setMenu(null) }
    window.addEventListener('keydown', close)
    return () => window.removeEventListener('keydown', close)
  }, [menu])

  // Only the newest request may fill the list, so a slow folder cannot overwrite the one you opened.
  const loadFolder = (p) => {
    const mine = ++requestNo.current
    shareApi.tree(share.id, p)
      .then((r) => { if (mine === requestNo.current) setEntries(r.entries) })
      .catch((e) => {
        if (mine !== requestNo.current) return
        setEntries([])
        toast(e.message, 'error')
      })
  }
  const reload = () => loadFolder(pathRef.current)

  useEffect(() => {
    pathRef.current = path
    setEntries(null)
    loadFolder(path)
  }, [path]) // eslint-disable-line react-hooks/exhaustive-deps

  const navigate = (p) => {
    setMenu(null)
    setRenaming(null)
    renameRef.current = null
    setSelected([])
    anchor.current = null
    setFilter('')
    setPath(p)
  }

  const shown = useMemo(() => {
    const q = filter.trim().toLowerCase()
    const list = (entries || []).filter((e) => !q || e.name.toLowerCase().includes(q))
    const sign = sort.dir === 'asc' ? 1 : -1
    const compare = {
      name: (a, b) => a.name.localeCompare(b.name, undefined, { numeric: true, sensitivity: 'base' }),
      modified: (a, b) => Date.parse(a.modifiedUtc) - Date.parse(b.modifiedUtc),
      size: (a, b) => a.size - b.size,
    }[sort.key]
    // Folders stay above files, as in Explorer; the chosen column orders each group.
    return list.sort((a, b) => (a.isDir !== b.isDir ? (a.isDir ? -1 : 1) : sign * compare(a, b)))
  }, [entries, filter, sort])

  const picked = useMemo(() => {
    const chosen = new Set(selected)
    return (entries || []).filter((e) => chosen.has(e.path))
  }, [entries, selected])
  const selectedSet = new Set(selected)

  const toggleSort = (key) => setSort((s) => (s.key === key
    ? { key, dir: s.dir === 'asc' ? 'desc' : 'asc' }
    : { key, dir: 'asc' }))

  const clearSelection = () => { setSelected([]); anchor.current = null }

  // Click selects, Ctrl-click adds or removes one, Shift-click selects the run from the last click.
  const clickRow = (ev, entry, index) => {
    if (ev.shiftKey && anchor.current !== null) {
      const from = shown.findIndex((e) => e.path === anchor.current)
      if (from >= 0) {
        const [a, b] = from < index ? [from, index] : [index, from]
        setSelected(shown.slice(a, b + 1).map((e) => e.path))
        return
      }
    }
    if (ev.ctrlKey || ev.metaKey) {
      setSelected((s) => (s.includes(entry.path) ? s.filter((p) => p !== entry.path) : [...s, entry.path]))
    } else {
      setSelected([entry.path])
    }
    anchor.current = entry.path
  }

  // Double-click (or Enter) opens a folder. A file opens in a new tab, or downloads when the browser cannot show it.
  const openEntry = (e) => {
    setMenu(null)
    if (e.isDir) navigate(e.path)
    else window.open(shareApi.fileUrl(share.id, e.path, true), '_blank', 'noopener')
  }

  const downloadEntry = (e) => {
    setMenu(null)
    window.open(e.isDir ? shareApi.zipUrl(share.id, e.path) : shareApi.fileUrl(share.id, e.path, false), '_blank', 'noopener')
  }

  // A new folder starts as "New folder" (or "New folder (2)"...) and opens straight into rename, as in Explorer.
  const newFolder = () => {
    setMenu(null)
    run(() => shareApi.mkdir(share.id, pathRef.current, 'New folder'), {
      onSuccess: (r) => {
        reload()
        beginRename({ path: r.path, name: baseName(r.path), isDir: true })
      },
    })
  }

  const beginRename = (e) => {
    setMenu(null)
    const edit = { path: e.path, name: e.name, isDir: e.isDir, draft: e.name }
    renameRef.current = edit
    setSelected([e.path])
    anchor.current = e.path
    setRenaming(edit)
  }

  // Enter and Escape end the edit, and so does the blur that follows. The ref makes sure it is saved once.
  const endRename = (save, draft) => {
    const edit = renameRef.current
    if (!edit) return
    renameRef.current = null
    setRenaming(null)
    const name = (draft ?? '').trim()
    if (!save || !name || name === edit.name) return
    run(() => shareApi.renameItem(share.id, edit.path, name), {
      onSuccess: (r) => {
        setSelected([r.path])
        anchor.current = r.path
        reload()
      },
    })
  }

  const deletePicked = async () => {
    setMenu(null)
    const items = picked
    if (!items.length) return
    const what = items.length === 1
      ? `${items[0].isDir ? 'folder' : 'file'} "${items[0].name}"${items[0].isDir ? ' and everything in it' : ''}`
      : plural(items.length, 'item')
    if (!(await askConfirm(`Delete ${what} from this share? This cannot be undone.`, { action: 'Delete' }))) return
    await run(async () => {
      for (const e of items) await shareApi.removeItem(share.id, e.path)
    })
    clearSelection()
    reload()
    onChanged()
  }

  const openMenu = (ev, entry) => {
    ev.preventDefault()
    ev.stopPropagation()
    if (renameRef.current) return
    if (!entry) clearSelection()
    else if (!selectedSet.has(entry.path)) {
      setSelected([entry.path])
      anchor.current = entry.path
    }
    setMenu({ x: ev.clientX, y: ev.clientY, entry })
  }

  // One batch is one drop or one picker choice. Batches run one after another; a batch started while
  // another runs adds to the same progress card. Each batch goes to the folder that was open when it started.
  // A batch may be given its own folder (retries); otherwise it goes to the folder open right now.
  const startUpload = (items, target = pathRef.current) => {
    if (!items.length) return
    if (uploadsPending.current === 0) uploadAbort.current = new AbortController()
    const signal = uploadAbort.current.signal
    const size = items.reduce((n, i) => n + i.file.size, 0)
    uploadsPending.current += 1
    setUpload((u) => (u && !u.finished
      ? { ...u, total: u.total + items.length, totalBytes: u.totalBytes + size }
      : { total: items.length, totalBytes: size, done: 0, failed: 0, skipped: 0, bytesDone: 0, loaded: 0, errors: [], retry: [], wasCancelled: false, finished: false }))
    uploadQueue.current = uploadQueue.current
      .then(() => sendBatch(items, target, signal))
      .catch((e) => toast(e.message, 'error'))
  }

  // Cancel stops the request in flight and everything queued behind it; files not yet sent are counted as not sent.
  const cancelUpload = () => {
    uploadAbort.current?.abort()
    setUpload((u) => (u ? { ...u, wasCancelled: true } : u))
  }

  // Retry sends the refused and failed files again, each to the folder it was meant for.
  const retryUpload = () => {
    const byTarget = new Map()
    for (const r of upload?.retry || []) {
      if (!byTarget.has(r.target)) byTarget.set(r.target, [])
      byTarget.get(r.target).push(r.item)
    }
    for (const [target, items] of byTarget) startUpload(items, target)
  }

  const sendBatch = async (items, target, signal) => {
    try {
      if (signal.aborted) {
        setUpload((u) => (u ? { ...u, skipped: u.skipped + items.length } : u))
        return
      }
      // One request per folder, so a folder tree arrives in a few requests rather than one per file.
      const groups = new Map()
      for (const item of items) {
        const folder = item.rel.includes('/') ? item.rel.slice(0, item.rel.lastIndexOf('/')) : ''
        if (!groups.has(folder)) groups.set(folder, [])
        groups.get(folder).push(item)
      }
      for (const group of groups.values()) {
        if (signal.aborted) {
          setUpload((u) => (u ? { ...u, skipped: u.skipped + group.length } : u))
          continue
        }
        const groupBytes = group.reduce((n, i) => n + i.file.size, 0)
        try {
          // The request body is the file bytes plus multipart overhead, so progress is scaled back to file bytes.
          const res = await shareUpload(share.id, target, group, (loaded, total) => setUpload((u) => (u ? { ...u, loaded: total ? Math.round(groupBytes * (loaded / total)) : 0 } : u)), signal)
          // The server names each refused file by its position in the group, so a retry sends exactly that file.
          const refused = (res?.errors || [])
            .filter((r) => group[r.index])
            .map((r) => ({ item: group[r.index], message: `${r.name}: ${r.message}` }))
          const refusedBytes = refused.reduce((n, r) => n + r.item.file.size, 0)
          setUpload((u) => (u ? {
            ...u,
            done: u.done + group.length - refused.length,
            failed: u.failed + refused.length,
            bytesDone: u.bytesDone + groupBytes - refusedBytes,
            errors: [...u.errors, ...refused.map((r) => r.message)],
            retry: [...u.retry, ...refused.map((r) => ({ item: r.item, target }))],
            loaded: 0,
          } : u))
        } catch (e) {
          if (e.name === 'AbortError') {
            setUpload((u) => (u ? { ...u, skipped: u.skipped + group.length, loaded: 0 } : u))
          } else {
            setUpload((u) => (u ? {
              ...u,
              failed: u.failed + group.length,
              errors: [...u.errors, e.message],
              retry: [...u.retry, ...group.map((item) => ({ item, target }))],
              loaded: 0,
            } : u))
          }
        }
      }
    } finally {
      uploadsPending.current -= 1
      if (uploadsPending.current === 0) setUpload((u) => (u ? { ...u, finished: true, loaded: 0 } : u))
      reload()
      onChanged()
    }
  }

  const pickFiles = (list) => startUpload([...list].map((f) => ({ file: f, rel: f.webkitRelativePath || f.name })))

  const onDragEnter = (e) => {
    if (!isFileDrag(e)) return
    e.preventDefault()
    dragDepth.current += 1
    setDragOver(true)
  }
  const onDragLeave = () => {
    dragDepth.current = Math.max(0, dragDepth.current - 1)
    if (dragDepth.current === 0) setDragOver(false)
  }
  const onDragOver = (e) => {
    if (!isFileDrag(e)) return
    e.preventDefault()
    e.dataTransfer.dropEffect = 'copy'
  }
  const onDrop = async (e) => {
    e.preventDefault()
    dragDepth.current = 0
    setDragOver(false)
    if (!isFileDrag(e)) return
    const dt = e.dataTransfer
    // Take the entries now: the drag data is gone once this handler has returned.
    const handles = Array.from(dt.items || []).map((i) => (i.webkitGetAsEntry ? i.webkitGetAsEntry() : null)).filter(Boolean)
    const items = handles.length
      ? await droppedItems(handles)
      : Array.from(dt.files || []).map((f) => ({ file: f, rel: f.name }))
    startUpload(items)
  }

  const onKeyDown = (e) => {
    if (e.target !== e.currentTarget) return // the filter and rename boxes handle their own keys
    const mod = e.ctrlKey || e.metaKey
    if (e.key === 'Delete') { e.preventDefault(); deletePicked() }
    else if (e.key === 'F2' && picked.length === 1) { e.preventDefault(); beginRename(picked[0]) }
    else if (e.key === 'Enter' && picked.length === 1) { e.preventDefault(); openEntry(picked[0]) }
    else if (e.key === 'Backspace' && path) { e.preventDefault(); navigate(parentOf(path)) }
    else if (e.key === 'Escape') clearSelection()
    else if (mod && e.key.toLowerCase() === 'a') { e.preventDefault(); setSelected(shown.map((x) => x.path)) }
    else if ((e.key === 'ArrowDown' || e.key === 'ArrowUp') && shown.length) {
      e.preventDefault()
      const at = shown.findIndex((x) => x.path === anchor.current)
      const next = shown[Math.min(shown.length - 1, Math.max(0, at + (e.key === 'ArrowDown' ? 1 : -1)))]
      setSelected([next.path])
      anchor.current = next.path
    }
  }

  function contextItems() {
    if (!menu) return []
    if (!menu.entry) {
      return [
        { label: 'New folder', run: newFolder },
        { label: 'Upload files', run: () => fileInput.current?.click() },
        { label: 'Upload folder', run: () => folderInput.current?.click() },
        { label: 'Refresh', run: reload },
      ]
    }
    if (picked.length > 1) return [{ label: `Delete ${picked.length} items`, danger: true, run: deletePicked }]
    return [
      { label: 'Open', run: () => openEntry(menu.entry) },
      { label: menu.entry.isDir ? 'Download as zip' : 'Download', run: () => downloadEntry(menu.entry) },
      { label: 'Rename', run: () => beginRename(menu.entry) },
      { label: 'Delete', danger: true, run: deletePicked },
    ]
  }
  const menuItems = contextItems()
  const menuPos = menu ? {
    top: Math.max(8, Math.min(menu.y, window.innerHeight - menuItems.length * 34 - 16)),
    left: Math.max(8, Math.min(menu.x, window.innerWidth - 240)),
  } : null

  const sortHead = (key, label) => (
    <button type="button" onClick={() => toggleSort(key)}>
      {label}
      {sort.key === key && (sort.dir === 'asc' ? <ChevronUp /> : <ChevronDown />)}
    </button>
  )

  const parts = path ? path.split('/') : []
  const link = linkFor(state, share)
  const publicUrl = `${state.localUrl}${share.path}`

  const uploadPct = !upload ? 0
    : upload.totalBytes ? Math.min(100, Math.round(((upload.bytesDone + upload.loaded) / upload.totalBytes) * 100))
      : upload.finished ? 100 : 0
  const uploadTitle = !upload ? ''
    : !upload.finished ? `Uploading ${plural(upload.total, 'file')}`
      : upload.wasCancelled ? 'Upload cancelled'
        : upload.failed ? 'Upload finished with errors' : 'Upload completed'
  const uploadSummary = !upload ? ''
    : upload.finished
      ? [`${plural(upload.done, 'file')} uploaded`, upload.failed ? `${upload.failed} failed` : '', upload.skipped ? `${upload.skipped} not sent` : '']
        .filter(Boolean).join(' · ')
      : `${upload.done} of ${upload.total} done · ${bytes(upload.bytesDone + upload.loaded)} of ${bytes(upload.totalBytes)}`

  return (
    <div className="section">
      <div className="flex-between items-center" style={{ gap: 12, flexWrap: 'wrap' }}>
        <div style={{ minWidth: 0 }}>
          <div style={{ fontWeight: 500 }}>{share.name}</div>
          <div className="mono text-secondary" style={{ fontSize: 12, wordBreak: 'break-all' }}>{link}</div>
          {state.addresses.length > 1 && (
            <div className="text-secondary" style={{ fontSize: 12 }}>
              Other addresses: {state.addresses.slice(1).map((a) => `http://${a}:${state.port}${share.path}`).join('  ')}
            </div>
          )}
        </div>
        <div className="flex gap-6 items-center">
          <button className="btn btn-sm btn-secondary" disabled={busy || !state.running} onClick={() => onCopy(link)}>
            <Copy /> Copy link
          </button>
          <button className="btn btn-sm btn-ghost" title="Open the page visitors see" onClick={() => window.open(publicUrl, '_blank')}>
            <ArrowUpRight /> Preview
          </button>
        </div>
      </div>

      <div
        ref={surface}
        tabIndex={0}
        className={`explorer${dragOver ? ' drop-active' : ''}`}
        style={{ marginTop: 14 }}
        onKeyDown={onKeyDown}
        onDragEnter={onDragEnter}
        onDragOver={onDragOver}
        onDragLeave={onDragLeave}
        onDrop={onDrop}
      >
        <input ref={fileInput} type="file" multiple hidden onChange={(e) => { pickFiles(e.target.files); e.target.value = '' }} />
        <input ref={folderInput} type="file" multiple hidden onChange={(e) => { pickFiles(e.target.files); e.target.value = '' }} />

        <div className="explorer-toolbar">
          <button className="btn btn-sm btn-primary" onClick={() => fileInput.current?.click()}><Upload /> Upload files</button>
          <button className="btn btn-sm btn-secondary" onClick={() => folderInput.current?.click()}><Upload /> Upload folder</button>
          <button className="btn btn-sm btn-secondary" disabled={busy} onClick={newFolder}><FolderPlus /> New folder</button>
          {picked.length > 0 && <span className="explorer-sep" />}
          {picked.length === 1 && (
            <button className="btn btn-sm btn-secondary" disabled={busy} onClick={() => beginRename(picked[0])}><Pencil /> Rename</button>
          )}
          {picked.length === 1 && (
            <button className="btn btn-sm btn-secondary" onClick={() => downloadEntry(picked[0])}><Download /> Download</button>
          )}
          {picked.length > 0 && (
            <button className="btn btn-sm btn-ghost btn-danger" disabled={busy} onClick={deletePicked}>
              <Trash2 /> {picked.length > 1 ? `Delete ${picked.length}` : 'Delete'}
            </button>
          )}
          <span className="explorer-spacer" />
          <input className="explorer-filter" placeholder="Filter this folder" value={filter} onChange={(e) => setFilter(e.target.value)} />
          <button className="btn btn-sm btn-ghost btn-icon" title="Refresh" onClick={reload}><RefreshCw /></button>
        </div>

        <div className="explorer-path">
          <button className="btn btn-sm btn-ghost btn-icon" title="Up one folder" disabled={!path} onClick={() => navigate(parentOf(path))}><ArrowUp /></button>
          <nav className="explorer-crumbs">
            {path
              ? <button type="button" onClick={() => navigate('')}>{share.name}</button>
              : <span className="here">{share.name}</span>}
            {parts.map((part, i) => {
              const to = parts.slice(0, i + 1).join('/')
              return (
                <span key={to} className="explorer-crumb">
                  <span className="sep">/</span>
                  {i === parts.length - 1
                    ? <span className="here">{part}</span>
                    : <button type="button" onClick={() => navigate(to)}>{part}</button>}
                </span>
              )
            })}
          </nav>
        </div>

        <div className="explorer-cols">
          {sortHead('name', 'Name')}
          {sortHead('modified', 'Modified')}
          {sortHead('size', 'Size')}
        </div>
        <div
          className="explorer-rows"
          onClick={(e) => { if (!e.target.closest('.list-row')) clearSelection() }}
          onContextMenu={(e) => { if (!e.target.closest('.list-row')) openMenu(e, null) }}
        >
          {entries === null ? (
            <Loading label="folder" />
          ) : shown.length === 0 ? (
            <div className="text-secondary explorer-empty">
              {entries.length === 0 ? 'This folder is empty. Upload files, or drop them in.' : 'Nothing here matches the filter.'}
            </div>
          ) : (
            <div className="list">
              {shown.map((e, index) => {
                const isRenaming = renaming?.path === e.path
                return (
                  <div
                    key={e.path}
                    className={`list-row explorer-row${selectedSet.has(e.path) ? ' selected' : ''}`}
                    onClick={(ev) => { if (!isRenaming) clickRow(ev, e, index) }}
                    onDoubleClick={() => { if (!isRenaming) openEntry(e) }}
                    onContextMenu={(ev) => { if (!isRenaming) openMenu(ev, e) }}
                  >
                    <div className="explorer-name">
                      {e.isDir ? <Folder className="icon-muted" /> : <FileIcon className="icon-muted" />}
                      {isRenaming ? (
                        <input
                          className="explorer-rename"
                          value={renaming.draft}
                          autoFocus
                          onChange={(ev) => setRenaming((r) => ({ ...r, draft: ev.target.value }))}
                          onFocus={(ev) => {
                            // Select the name but not the extension, as Explorer does.
                            const dot = renaming.isDir ? -1 : ev.target.value.lastIndexOf('.')
                            ev.target.setSelectionRange(0, dot > 0 ? dot : ev.target.value.length)
                          }}
                          onKeyDown={(ev) => {
                            ev.stopPropagation()
                            if (ev.key === 'Enter' || ev.key === 'Escape') {
                              ev.preventDefault()
                              endRename(ev.key === 'Enter', ev.currentTarget.value)
                              surface.current?.focus()
                            }
                          }}
                          onBlur={(ev) => endRename(true, ev.currentTarget.value)}
                          onClick={(ev) => ev.stopPropagation()}
                          onDoubleClick={(ev) => ev.stopPropagation()}
                        />
                      ) : <span>{e.name}</span>}
                    </div>
                    <span className="text-secondary">{fmtDateTime(e.modifiedUtc)}</span>
                    <span className="text-secondary">{e.isDir ? '' : bytes(e.size)}</span>
                  </div>
                )
              })}
            </div>
          )}
        </div>

        {entries !== null && (
          <div className="explorer-status text-secondary">
            <span>{plural(shown.length, 'item')}{picked.length ? ` · ${picked.length} selected` : ''}</span>
            <span>Drop files or folders here to upload</span>
          </div>
        )}
      </div>

      {menu && (
        <>
          <div className="menu-backdrop" onMouseDown={() => setMenu(null)} onContextMenu={(e) => { e.preventDefault(); setMenu(null) }} />
          <div className="menu menu-anchored" style={menuPos} onMouseDown={(e) => e.stopPropagation()}>
            {menuItems.map((item) => (
              <button
                key={item.label}
                className={`menu-item${item.danger ? ' danger' : ''}`}
                onClick={() => { setMenu(null); item.run() }}
              >
                {item.label}
              </button>
            ))}
          </div>
        </>
      )}

      {upload && (
        <div className="upload-card" role="status" aria-live="polite">
          <div className="upload-head">
            {!upload.finished ? <Upload className="upload-icon" />
              : upload.failed || upload.wasCancelled ? <AlertCircle className="upload-icon err" />
                : <CheckCircle2 className="upload-icon ok" />}
            <span>{uploadTitle}</span>
            {!upload.finished && (
              <button className="btn btn-sm btn-ghost" onClick={cancelUpload}>Cancel</button>
            )}
            {upload.finished && (
              <button className="btn btn-sm btn-ghost btn-icon" aria-label="Close" onClick={() => setUpload(null)}><X /></button>
            )}
          </div>
          <div className="upload-bar"><div style={{ width: `${uploadPct}%` }} /></div>
          <div className="upload-sub text-secondary">{uploadSummary}</div>
          {upload.errors.length > 0 && (
            <div className="upload-sub text-error">
              {upload.errors[0]}{upload.errors.length > 1 ? ` (and ${upload.errors.length - 1} more)` : ''}
            </div>
          )}
          {upload.finished && upload.retry.length > 0 && (
            <button className="btn btn-sm btn-secondary" style={{ marginTop: 10 }} onClick={retryUpload}>
              <RefreshCw /> Retry {plural(upload.retry.length, 'file')}
            </button>
          )}
        </div>
      )}
    </div>
  )
}
