import { useEffect, useMemo, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { DiffView, DiffModeEnum } from '@git-diff-view/react'
import '@git-diff-view/react/styles/diff-view-pure.css'
import '../diff.css'
import { gitApi } from '../api.js'

const STATUS_LABEL = {
  A: 'Added',
  M: 'Modified',
  D: 'Deleted',
  R: 'Renamed',
  C: 'Copied',
  T: 'Type changed',
  U: 'Unmerged',
  '?': 'New file',
}

const FILE_LANG = {
  js: 'javascript',
  jsx: 'javascript',
  ts: 'typescript',
  tsx: 'typescript',
  cs: 'csharp',
  java: 'java',
  py: 'python',
  go: 'go',
  rs: 'rust',
  rb: 'ruby',
  php: 'php',
  html: 'html',
  css: 'css',
  scss: 'scss',
  json: 'json',
  md: 'markdown',
  yml: 'yaml',
  yaml: 'yaml',
  sh: 'bash',
  ps1: 'powershell',
  sql: 'sql',
  xml: 'xml',
}

export function languageFor(path) {
  const ext = (path.split('.').pop() || '').toLowerCase()
  return FILE_LANG[ext] || 'text'
}

// The library parses each entry as a complete unified diff: the `diff --git` /
// `---` / `+++` header is mandatory, and its header parser gives up without it (so the
// patch silently renders as empty). Split per file and keep the header with each hunk.
// Only the trailing newline Cmd.Output adds is trimmed -- a blanket \s+ trim would also
// eat a final blank context line and change the last hunk's line counts.
export function hunksFromPatch(patch) {
  if (!patch) return []
  const trimmed = patch.replace(/\r\n/g, '\n').replace(/\n$/, '')
  if (!trimmed) return []
  const lines = trimmed.split('\n')

  const blocks = []
  let current = null
  for (const line of lines) {
    if (line.startsWith('diff --git ')) {
      if (current) blocks.push(current.join('\n'))
      current = [line]
    } else if (current) {
      current.push(line)
    }
  }
  if (current) blocks.push(current.join('\n'))

  // No `diff --git` preamble (e.g. a bare --no-index patch): pass the text through whole.
  return blocks.length > 0 ? blocks : [trimmed]
}

export function currentTheme() {
  return document.documentElement.dataset.theme === 'dark' ? 'dark' : 'light'
}

// One file's diff, embedded in another page (the Git section's diff tabs).
// Same rendering as the diff window; the caller supplies the file and the mode/commit.
export function FileDiff({ repoId, mode, commit, file }) {
  const [patch, setPatch] = useState('')
  const [oldContent, setOldContent] = useState('')
  const [newContent, setNewContent] = useState('')
  const [tooLarge, setTooLarge] = useState(false)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [split, setSplit] = useState(true)
  const [theme, setTheme] = useState(currentTheme())

  useEffect(() => {
    const id = setInterval(() => setTheme(currentTheme()), 800)
    return () => clearInterval(id)
  }, [])

  useEffect(() => {
    setPatch(''); setOldContent(''); setNewContent(''); setError(''); setTooLarge(false)
    if (file.binary) { setLoading(false); return }
    let cancelled = false
    setLoading(true)
    gitApi
      .diffPatch(repoId, mode, commit, file.path, file.oldPath, null)
      .then((res) => {
        if (cancelled) return
        setPatch(res?.patch || '')
        setOldContent(res?.oldContent || '')
        setNewContent(res?.newContent || '')
        setTooLarge(res?.tooLarge === true)
        setError(res?.failures?.join('\n') || '')
      })
      .catch((e) => !cancelled && setError(String(e)))
      .finally(() => !cancelled && setLoading(false))
    return () => { cancelled = true }
  }, [repoId, mode, commit, file])

  const hunks = useMemo(() => hunksFromPatch(patch), [patch])
  const diffData = useMemo(() => ({
    oldFile: { fileName: file.path, fileLang: languageFor(file.path), content: oldContent },
    newFile: { fileName: file.path, fileLang: languageFor(file.path), content: newContent },
    hunks,
  }), [file.path, oldContent, newContent, hunks])

  return (
    <div className="git-file-diff">
      <div className="diff-main-header">
        <span className="mono">{file.path}</span>
        <span className="diff-actions">
          <button className="btn btn-ghost btn-sm" onClick={() => setSplit((s) => !s)}>{split ? 'Unified' : 'Split'}</button>
        </span>
      </div>
      <div className="diff-view-host">
        {error && <div className="diff-error">{error}</div>}
        {file.binary && <div className="diff-empty">Binary file — no text diff.</div>}
        {!file.binary && loading && <div className="diff-empty">Loading diff…</div>}
        {!file.binary && !loading && tooLarge && <div className="diff-empty">Diff is too large to render here.</div>}
        {!file.binary && !loading && !tooLarge && hunks.length === 0 && !error && <div className="diff-empty">No textual changes.</div>}
        {!file.binary && !loading && !tooLarge && hunks.length > 0 && (
          <DiffView
            data={diffData}
            diffViewMode={split ? DiffModeEnum.Split : DiffModeEnum.Unified}
            diffViewTheme={theme}
            diffViewWrap
            diffViewHighlight
          />
        )}
      </div>
    </div>
  )
}

export default function Diff() {
  const [params] = useSearchParams()
  const repoId = params.get('repo')
  const modeParam = params.get('mode')
  const mode = modeParam === 'commit' || modeParam === 'compare' ? modeParam : 'working'
  const commit = params.get('commit')
  const baseRef = params.get('base')

  const [files, setFiles] = useState([])
  const [selected, setSelected] = useState(null)
  const [patch, setPatch] = useState('')
  const [oldContent, setOldContent] = useState('')
  const [newContent, setNewContent] = useState('')
  const [tooLarge, setTooLarge] = useState(false)
  const [loadingFiles, setLoadingFiles] = useState(true)
  const [loadingPatch, setLoadingPatch] = useState(false)
  const [error, setError] = useState('')
  const [filter, setFilter] = useState('')
  const [split, setSplit] = useState(true)
  // What the main panel shows for the selected file: its diff, line-by-line blame, or its commit history.
  const [view, setView] = useState('diff')
  const [fileInfo, setFileInfo] = useState(null)
  const [theme, setTheme] = useState(currentTheme())
  const listRef = useRef(null)

  // AShort's theme toggle may not reload; poll the attribute so the diff colours follow.
  useEffect(() => {
    const id = setInterval(() => setTheme(currentTheme()), 800)
    return () => clearInterval(id)
  }, [])

  useEffect(() => {
    if (!repoId) {
      setError('No repository id in the URL.')
      setLoadingFiles(false)
      return
    }
    let cancelled = false
    setLoadingFiles(true)
    gitApi
      .diffFiles(repoId, mode, commit, baseRef)
      .then((res) => {
        if (cancelled) return
        const list = res?.files || []
        setFiles(list)
        setError((res?.failures || []).join('\n'))
        if (list.length > 0) setSelected(list[0])
      })
      .catch((e) => !cancelled && setError(String(e)))
      .finally(() => !cancelled && setLoadingFiles(false))
    return () => {
      cancelled = true
    }
  }, [repoId, mode, commit, baseRef])

  useEffect(() => {
    if (!repoId || !selected) return
    if (selected.binary) {
      setPatch('')
      return
    }
    let cancelled = false
    setLoadingPatch(true)
    // Clear the previous file's patch/error up front: the header already shows the new path,
    // so leaving the old diff (or a stale red banner) visible is actively misleading.
    setPatch('')
    setOldContent('')
    setNewContent('')
    setError('')
    setTooLarge(false)
    gitApi
      .diffPatch(repoId, mode, commit, selected.path, selected.oldPath, baseRef)
      .then((res) => {
        if (cancelled) return
        setPatch(res?.patch || '')
        setOldContent(res?.oldContent || '')
        setNewContent(res?.newContent || '')
        setTooLarge(res?.tooLarge === true)
        // Always overwrite the error: a later success must clear an earlier failure's banner.
        setError(res?.failures?.join('\n') || '')
      })
      .catch((e) => !cancelled && setError(String(e)))
      .finally(() => !cancelled && setLoadingPatch(false))
    return () => {
      cancelled = true
    }
  }, [repoId, mode, commit, baseRef, selected])

  useEffect(() => { setView('diff') }, [selected])

  useEffect(() => {
    if (!repoId || !selected || view === 'diff') return
    let cancelled = false
    setFileInfo(null)
    const load = view === 'blame' ? gitApi.fileBlame : gitApi.fileHistory
    load(repoId, selected.path)
      .then((res) => { if (!cancelled) setFileInfo(res) })
      .catch((e) => { if (!cancelled) setFileInfo({ failures: [String(e)] }) })
    return () => { cancelled = true }
  }, [repoId, selected, view])

  const visible = useMemo(() => {
    if (!filter) return files
    const needle = filter.toLowerCase()
    return files.filter((f) => f.path.toLowerCase().includes(needle))
  }, [files, filter])

  const onKeyDown = (e) => {
    // Arrow keys belong to the caret while the filter box has focus.
    if (e.target.tagName === 'INPUT') return
    if (!visible.length) return
    const index = visible.findIndex((f) => f.path === selected?.path)
    if (e.key === 'ArrowDown') {
      e.preventDefault()
      setSelected(visible[Math.min(visible.length - 1, index + 1)])
    } else if (e.key === 'ArrowUp') {
      e.preventDefault()
      setSelected(visible[Math.max(0, index - 1)])
    }
  }

  const hunks = useMemo(() => hunksFromPatch(patch), [patch])
  const fileName = selected?.path || ''

  const diffData = useMemo(
    () => ({
      oldFile: { fileName, fileLang: languageFor(fileName), content: oldContent },
      newFile: { fileName, fileLang: languageFor(fileName), content: newContent },
      hunks,
    }),
    [fileName, oldContent, newContent, hunks]
  )

  return (
    <div className="diff-page" tabIndex={0} onKeyDown={onKeyDown}>
      <aside className="diff-files">
        <div className="diff-files-header">
          <span className="diff-title">
            {mode === 'compare' ? `${baseRef} → ${commit}` : mode === 'commit' ? 'Commit diff' : 'Working tree'}
            <span className="text-secondary diff-count">{files.length} file{files.length === 1 ? '' : 's'}</span>
          </span>
          <div className="diff-actions">
            <button className="btn btn-ghost btn-sm" onClick={() => setSplit((s) => !s)} title="Toggle unified/split">
              {split ? 'Unified' : 'Split'}
            </button>
          </div>
        </div>
        <input
          className="diff-filter"
          placeholder="Filter files…"
          value={filter}
          onChange={(e) => setFilter(e.target.value)}
        />
        <div className="diff-file-list" ref={listRef}>
          {loadingFiles && <div className="diff-empty">Loading…</div>}
          {!loadingFiles && visible.length === 0 && <div className="diff-empty">No changed files.</div>}
          {visible.map((f) => (
            <button
              key={f.path}
              className={`diff-file${f.path === selected?.path ? ' active' : ''}`}
              onClick={() => setSelected(f)}
              title={STATUS_LABEL[f.status] || f.status}
            >
              <span className={`diff-status diff-status-${f.status}`}>{f.status}</span>
              <span className="diff-file-path" title={f.path}>
                {f.path}
                {f.oldPath && <span className="text-secondary"> ← {f.oldPath}</span>}
              </span>
              <span className="diff-file-counts mono">
                {f.binary ? 'bin' : f.status === '?' ? 'new' : `+${f.additions} −${f.deletions}`}
              </span>
            </button>
          ))}
        </div>
      </aside>

      <section className="diff-main">
        {error && <div className="diff-error">{error}</div>}
        {selected && (
          <div className="diff-main-header">
            <span className="mono">{selected.path}</span>
            <span className="text-secondary">{STATUS_LABEL[selected.status] || selected.status}</span>
            <span className="diff-actions">
              {['diff', 'blame', 'history'].map((v) => (
                <button key={v} className={`btn btn-sm ${view === v ? 'btn-secondary' : 'btn-ghost'}`} onClick={() => setView(v)}>
                  {v[0].toUpperCase() + v.slice(1)}
                </button>
              ))}
            </span>
          </div>
        )}
        {selected && view !== 'diff' && (
          <div className="diff-view-host">
            {!fileInfo && <div className="diff-empty">Loading…</div>}
            {fileInfo?.failures?.length > 0 && <div className="diff-error">{fileInfo.failures.join('\n')}</div>}
            {view === 'blame' && fileInfo?.lines && (
              <table className="blame-table mono">
                <tbody>
                  {fileInfo.lines.map((l) => (
                    <tr key={l.line} title={l.summary}>
                      <td className="text-secondary">{l.shortId}</td>
                      <td className="text-secondary">{l.author}</td>
                      <td className="text-secondary">{new Date(l.date).toLocaleDateString()}</td>
                      <td className="text-secondary">{l.line}</td>
                      <td><pre>{l.content}</pre></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
            {view === 'history' && fileInfo?.commits && (
              <table className="blame-table">
                <tbody>
                  {fileInfo.commits.map((c) => (
                    <tr key={c.id}>
                      <td className="mono text-secondary">{c.shortId}</td>
                      <td>{c.message}</td>
                      <td className="text-secondary">{c.authorName}</td>
                      <td className="text-secondary">{new Date(c.date).toLocaleDateString()}</td>
                    </tr>
                  ))}
                  {fileInfo.commits.length === 0 && <tr><td className="text-secondary">No history.</td></tr>}
                </tbody>
              </table>
            )}
          </div>
        )}
        <div className="diff-view-host" hidden={view !== 'diff'}>
          {!selected && !loadingFiles && <div className="diff-empty">Select a file on the left.</div>}
          {selected && selected.binary && <div className="diff-empty">Binary file — no text diff.</div>}
          {selected && !selected.binary && loadingPatch && <div className="diff-empty">Loading diff…</div>}
          {selected && !selected.binary && !loadingPatch && tooLarge && (
            <div className="diff-empty">Diff is too large to render here — open it in VS Code instead.</div>
          )}
          {selected && !selected.binary && !loadingPatch && !tooLarge && hunks.length === 0 && (
            <div className="diff-empty">No textual changes (mode change or empty).</div>
          )}
          {selected && !selected.binary && !loadingPatch && hunks.length > 0 && (
            <DiffView
              data={diffData}
              diffViewMode={split ? DiffModeEnum.Split : DiffModeEnum.Unified}
              diffViewTheme={theme}
              diffViewWrap
              diffViewHighlight
            />
          )}
        </div>
      </section>
    </div>
  )
}
