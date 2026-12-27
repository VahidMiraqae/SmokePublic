import { lazy, memo, Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  RefreshCw, Plus, X, Folder, FolderOpen, GitBranch, Tag, Archive, Cloud,
  Pin, Check, ChevronRight, ChevronDown, Play, Trash2, Copy, Upload, Download,
  GitMerge, FileDiff, RotateCcw, Square, Save, Package, Pencil,
  ChevronsDownUp, ChevronsUpDown, Clock, ArrowDownUp, Globe, GitFork, Boxes, History,
} from 'lucide-react'
import { gitApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import Dialog from '../components/Dialog.jsx'
import DirectoryPicker from '../components/DirectoryPicker.jsx'
import Loading from '../components/Loading.jsx'
import PagePending from '../components/PagePending.jsx'
import PageShell from '../components/PageShell.jsx'
import { usePrompt } from '../components/PromptDialog.jsx'
import { askConfirm } from '../lib/confirm.js'
import { useVisibilityRefresh } from '../lib/useVisibilityRefresh.js'
import { useAsyncEffect } from '../lib/useAsyncEffect.js'
import Field from '../components/Field.jsx'

// The diff view pulls in the large diff library, so it loads only when a diff tab opens.
const FileDiffView = lazy(() => import('./Diff.jsx').then((m) => ({ default: m.FileDiff })))

// Last repo tab the user viewed, restored across navigation and restarts.
const ACTIVE_REPO_KEY = 'smoke-git-active-repo'

function readActiveRepoId() {
  try {
    return localStorage.getItem(ACTIVE_REPO_KEY) || null
  } catch {
    return null
  }
}

export default function Git() {
  const [state, setState] = useState(null)
  const [activeRepo, setActiveRepo] = useState(null)
  const [activeId, setActiveId] = useState(readActiveRepoId)
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState('')
  const [busy, setBusy] = useState(false)
  const [addOpen, setAddOpen] = useState(false)
  const [dialog, setDialog] = useState(null)
  // Selected linked worktree of the selected repo tab (path null = the main worktree).
  // The parent check drops the selection when another repo tab is chosen.
  const [view, setView] = useState({ parent: null, path: null, id: null })
  const [worktrees, setWorktrees] = useState([])
  const toast = useToast()

  // Read the current selection synchronously from inside callbacks, so a
  // response can be routed without waiting for a re-render.
  const activeIdRef = useRef(activeId)
  useEffect(() => { activeIdRef.current = activeId }, [activeId])

  // The repo whose detail is shown: the selected worktree, or the repo tab itself.
  const viewId = view.parent === activeId && view.id ? view.id : activeId
  const viewIdRef = useRef(viewId)
  useEffect(() => { viewIdRef.current = viewId }, [viewId])

  // Tabs come from /state and carry only { id, name }. The active repo's full
  // detail (tree, branches, commits) is a separate request, so opening Git no
  // longer builds every repo's tree and runs git log for each of them.
  // Keep the previous object when the server repeats the same detail, so the 5 s poll
  // does not re-render the page or rebuild the commit observer.
  const setRepoIfChanged = useCallback((dto) => {
    setActiveRepo((prev) => (prev && JSON.stringify(prev) === JSON.stringify(dto) ? prev : dto))
  }, [])

  const reloadActive = useCallback(async () => {
    const id = viewIdRef.current
    if (!id) return
    try {
      setRepoIfChanged(await gitApi.getRepo(id))
    } catch {
      // keep the previous detail rather than blanking the page
    }
  }, [setRepoIfChanged])

  // Returns true when the selection changed (the activeId effect then loads
  // the detail); false means the caller should reload the current one.
  const applyTabs = useCallback((s) => {
    if (!s || !Array.isArray(s.repos)) return false
    setState(s)
    const cur = activeIdRef.current
    const next = cur && s.repos.some((r) => r.id === cur) ? cur : (s.repos[0]?.id ?? null)
    if (next === cur) return false
    activeIdRef.current = next
    setActiveId(next)
    return true
  }, [])

  // A repo command returns { failures, state: <repo dto> }; a tab command returns { repos }
  // (sometimes wrapped as { id, state: { repos } }). Normalise all three shapes here so no
  // caller can hand applyTabs() the wrong one.
  const applyResponse = useCallback((r) => {
    if (!r) return
    if (Array.isArray(r.repos)) { if (!applyTabs(r)) reloadActive(); return }
    if (r.state && Array.isArray(r.state.repos)) { if (!applyTabs(r.state)) reloadActive(); return }
    if (r.state?.id) {
      // Only the repo the user is looking at; ignore anything else.
      if (r.state.id === viewIdRef.current) setRepoIfChanged(r.state)
    }
  }, [applyTabs, reloadActive, setRepoIfChanged])

  const refresh = useCallback(async () => {
    try {
      applyTabs(await gitApi.getState())
      setLoadError('')
    } catch (e) {
      // Not an empty list: that would look as if every repository was gone.
      setLoadError(e.message)
    }
  }, [applyTabs])

  useEffect(() => { refresh() }, [refresh])

  // Load the selected repo's detail whenever the tab changes.
  useAsyncEffect((isLive) => {
    if (!viewId) { setActiveRepo(null); setLoading(false); return }
    gitApi.getRepo(viewId)
      .then((dto) => { if (isLive()) setRepoIfChanged(dto) })
      .catch(() => {})
      .finally(() => { if (isLive()) setLoading(false) })
  }, [viewId])

  // Remember the selected repo tab so returning to Git reopens the same one.
  useEffect(() => {
    try {
      if (activeId) localStorage.setItem(ACTIVE_REPO_KEY, activeId)
      else localStorage.removeItem(ACTIVE_REPO_KEY)
    } catch {
      // storage may be unavailable; selection still works for this session
    }
  }, [activeId])

  // Linked worktrees of the selected repo tab; reloaded after each command so adds and removes show.
  useEffect(() => {
    if (!activeId) { setWorktrees([]); return }
    gitApi.worktrees(activeId).then((r) => setWorktrees(r.worktrees || [])).catch(() => setWorktrees([]))
  }, [activeId, busy])

  // Full detail for the selected tab only; loaded by the viewId effect.
  const repo = activeRepo && activeRepo.id === viewId ? activeRepo : null

  // Refresh the active repo when the window regains focus, the tab becomes
  // visible again, or every few seconds while idle. The DOM focus event alone
  // is not reliable in a hosted WebView, so visibility + polling back it up.
  const busyRef = useRef(busy)
  useEffect(() => { busyRef.current = busy }, [busy])

  // A slow refresh must not be overlapped by the next tick or wake.
  const refreshingRef = useRef(false)
  useVisibilityRefresh(() => {
    if (!viewId || busyRef.current || refreshingRef.current) return
    refreshingRef.current = true
    gitApi.refresh(viewId)
      .then(applyResponse)
      .catch(() => {})
      .finally(() => { refreshingRef.current = false })
  }, { ms: 5000 })

  async function run(fn, successMessage) {
    if (busy) return
    setBusy(true)
    try {
      const r = await fn()
      applyResponse(r)

      if (r?.failures?.length) r.failures.forEach((f) => toast(f, 'error'))
      else if (successMessage) toast(successMessage)
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setBusy(false)
    }
  }


  async function addRepo(directory) {
    setAddOpen(false)
    await run(() => gitApi.addRepo(directory), 'Repository added.')
  }

  async function initRepo(directory) {
    setAddOpen(false)
    await run(() => gitApi.initRepo(directory), 'Repository initialized.')
  }

  async function cloneRepo(url, parentDirectory, name) {
    setAddOpen(false)
    await run(() => gitApi.cloneRepo(url, parentDirectory, name), 'Repository cloned.')
  }

  async function closeRepo(id) {
    await run(() => gitApi.closeRepo(id))
  }

  async function openWorktree(w) {
    if (busy) return
    setBusy(true)
    try {
      const r = await gitApi.openWorktree(activeId, w.path)
      if (r.failures?.length) { r.failures.forEach((f) => toast(f, 'error')); return }
      setView({ parent: activeId, path: w.path, id: r.id })
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      setBusy(false)
    }
  }

  if (!state || (loading && !loadError)) return <PagePending title="Git" label="your repositories" error={loadError} onRetry={refresh} />

  return (
    <PageShell
      title="Git"
      subtitle="Browse and manage your repositories."
      fill
      actions={
          <>
            {repo?.busy && <span className="subtitle" role="status">Syncing…</span>}
            {repo && (
              <button className="btn btn-secondary btn-icon" disabled={busy}
                      onClick={() => run(() => gitApi.refresh(repo.id))} title="Refresh"><RefreshCw /></button>
            )}
            <button className="btn btn-primary" onClick={() => setAddOpen(true)}><Plus /> Add Repository</button>
          </>
        }
    >
    <div className="git-page">
      {state.repos.length === 0 && (
        <div className="section">
          <p className="text-secondary">No repositories yet. Add one to get started.</p>
        </div>
      )}


      {state.repos.length > 0 && (
        <>
          <div className="tabs">
            {state.repos.map((r, index) => (
              <button key={r.id} className={`tab${r.id === activeId ? ' active' : ''}`} draggable
                      onDragStart={(e) => e.dataTransfer.setData('text/plain', r.id)}
                      onDragOver={(e) => e.preventDefault()}
                      onDrop={(e) => { e.preventDefault(); const from = e.dataTransfer.getData('text/plain'); if (from && from !== r.id) run(() => gitApi.moveRepo(from, index)) }}
                      onClick={() => { activeIdRef.current = r.id; setActiveRepo(null); setActiveId(r.id) }}>
                {r.name || 'Untitled'}
                <span className="tab-close" title="Close"
                      onClick={(e) => { e.stopPropagation(); confirmThen(`Close '${r.name || 'Untitled'}'?`, 'Close', () => closeRepo(r.id)) }}><X /></span>
              </button>
            ))}
          </div>

          {worktrees.length > 1 && (
            <div className="tabs">
              {worktrees.map((w, i) => {
                const main = i === 0
                const selected = main ? !(view.parent === activeId && view.path) : view.parent === activeId && view.path === w.path
                return (
                  <button key={w.path} className={`tab${selected ? ' active' : ''}`} title={w.path}
                          onClick={() => (main ? setView({ parent: activeId, path: null, id: null }) : openWorktree(w))}>
                    {w.branch || 'detached'}
                  </button>
                )
              })}
            </div>
          )}

          {repo && (
            <RepoView repo={repo} busy={busy} run={run} setDialog={setDialog} />
          )}
          {!repo && activeId && <Loading label="repository" />}
        </>
      )}


      {addOpen && (
        <AddRepoDialog onCancel={() => setAddOpen(false)} onAdd={addRepo} onInit={initRepo} onClone={cloneRepo} />
      )}

      {dialog}
    </div>
    </PageShell>
  )
}

function RepoView({ repo, busy, run, setDialog }) {
  const [reflogLoading, setReflogLoading] = useState(false)
  const toast = useToast()
  const [filter, setFilter] = useState(repo.filter || '')
  const [allExpanded, setAllExpanded] = useState(false)
  const [dateMode, setDateMode] = useState(() => localStorage.getItem('gitDateMode') || 'absolute')

  function toggleDateMode() {
    setDateMode((m) => {
      const next = m === 'absolute' ? 'relative' : 'absolute'
      localStorage.setItem('gitDateMode', next)
      return next
    })
  }
  const [treeWidth, setTreeWidth] = useState(() => {
    const saved = Number(localStorage.getItem('gitTreeWidth'))
    return Number.isFinite(saved) && saved >= 200 ? saved : 300
  })
  const columnsRef = useRef(null)
  const stopResize = useRef(null)
  const filterTimer = useRef(null)
  const branchScrollRef = useRef(null)
  const commitListRef = useRef(null)
  const commitSentinelRef = useRef(null)
  const [pendingReveal, setPendingReveal] = useState(null)

  // Right column: the fixed commits tab plus closable diff tabs opened from the Changes panel.
  const [docTabs, setDocTabs] = useState([])
  const [activeDoc, setActiveDoc] = useState('commits')
  // Changes panel: current-branch changes (working tree) or the selected commit's files.
  const [changesTab, setChangesTab] = useState('working')
  const [selectedCommitId, setSelectedCommitId] = useState(null)
  const [workingFiles, setWorkingFiles] = useState(null)
  const [commitFiles, setCommitFiles] = useState(null)
  const selCommit = selectedCommitId ?? (repo.commits?.[0]?.id ?? null)

  useEffect(() => { setDocTabs([]); setActiveDoc('commits') }, [repo.id])
  useEffect(() => { setSelectedCommitId(null) }, [repo.id, repo.selectedBranch])

  // The working-tree list is reloaded only when the current branch's changes actually change.
  const workingKey = JSON.stringify((repo.tree ? findBranch(repo.tree, repo.checkedOutBranch) : null)?.changes ?? null)
  useEffect(() => {
    if (!repo.isValid) { setWorkingFiles(null); return }
    let live = true
    gitApi.diffFiles(repo.id, 'working', null)
      .then((r) => { if (live) setWorkingFiles(r.files || []) })
      .catch(() => {})
    return () => { live = false }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [repo.id, repo.isValid, workingKey])

  useEffect(() => {
    setCommitFiles(null)
    if (!repo.isValid || !selCommit) return
    let live = true
    gitApi.diffFiles(repo.id, 'commit', selCommit)
      .then((r) => { if (live) setCommitFiles(r.files || []) })
      .catch(() => {})
    return () => { live = false }
  }, [repo.id, repo.isValid, selCommit])

  function openDiff(file, source) {
    const mode = source === 'commit' ? 'commit' : 'working'
    const commit = source === 'commit' ? selCommit : null
    const key = `${mode}:${commit || ''}:${file.path}`
    setDocTabs((tabs) => (tabs.some((t) => t.key === key) ? tabs : [...tabs, { key, file, mode, commit }]))
    setActiveDoc(key)
  }

  function closeDiff(key) {
    setDocTabs((tabs) => tabs.filter((t) => t.key !== key))
    setActiveDoc((cur) => (cur === key ? 'commits' : cur))
  }

  // Infinite scroll over the commits list. The repo DTO already carries the
  // first page (repo.commits); these track the extra pages we append.
  const COMMIT_PAGE_SIZE = 50
  const [extraCommits, setExtraCommits] = useState([])
  const [commitsHasMore, setCommitsHasMore] = useState(true)
  // Commit search: results replace the list while a query is typed (null = not searching).
  const [search, setSearch] = useState('')
  const [searchAllRefs, setSearchAllRefs] = useState(false)
  const [searchResults, setSearchResults] = useState(null)
  const [searchHasMore, setSearchHasMore] = useState(false)
  const [commitsLoading, setCommitsLoading] = useState(false)
  const commitsBranchRef = useRef(null)
  const commitsLoadingRef = useRef(false)

  // Reset appended pages only when the repo, branch, or newest commit changes
  // (the repo polls every few seconds, which rebuilds the commits array
  // identity without the history actually changing).
  const firstCommitId = repo.commits?.[0]?.id ?? null
  useEffect(() => {
    setExtraCommits([])
    setCommitsHasMore((repo.commits?.length ?? 0) >= COMMIT_PAGE_SIZE)
    commitsBranchRef.current = repo.selectedBranch
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [repo.id, repo.selectedBranch, firstCommitId])

  // The commit arrays are read through refs, so the observer below is not rebuilt
  // when a poll or a page changes them.
  const repoCommitsRef = useRef(repo.commits)
  const extraCommitsRef = useRef(extraCommits)
  const searchResultsRef = useRef(searchResults)
  useEffect(() => {
    repoCommitsRef.current = repo.commits
    extraCommitsRef.current = extraCommits
    searchResultsRef.current = searchResults
  })

  const loadMoreCommits = useCallback(async () => {
    const results = searchResultsRef.current
    const searching = results !== null
    if (commitsLoadingRef.current || !(searching ? searchHasMore : commitsHasMore)) return
    const branch = commitsBranchRef.current
    if (!branch || branch !== repo.selectedBranch) return
    commitsLoadingRef.current = true
    setCommitsLoading(true)
    try {
      const skip = searching ? results.length : (repoCommitsRef.current?.length ?? 0) + extraCommitsRef.current.length
      const r = await gitApi.getCommitPage(repo.id, skip, COMMIT_PAGE_SIZE, searching ? search : '', searchAllRefs)
      // Drop the page if the user switched branches while it was in flight.
      if (commitsBranchRef.current !== repo.selectedBranch) return
      if (searching) {
        setSearchResults((prev) => prev.concat(r.commits || []))
        setSearchHasMore(Boolean(r.hasMore))
      } else {
        setExtraCommits((prev) => prev.concat(r.commits || []))
        setCommitsHasMore(Boolean(r.hasMore))
      }
    } catch {
      // keep what we have; the user can scroll again to retry
    } finally {
      commitsLoadingRef.current = false
      setCommitsLoading(false)
    }
  }, [repo.id, repo.selectedBranch, commitsHasMore, searchHasMore, search, searchAllRefs, COMMIT_PAGE_SIZE])

  // Debounced server-side search; clearing the box restores the normal list.
  useEffect(() => {
    if (!search.trim()) { setSearchResults(null); setSearchHasMore(false); return }
    let cancelled = false
    const timer = setTimeout(async () => {
      try {
        const r = await gitApi.getCommitPage(repo.id, 0, COMMIT_PAGE_SIZE, search, searchAllRefs)
        if (cancelled) return
        setSearchResults(r.commits || [])
        setSearchHasMore(Boolean(r.hasMore))
      } catch {
        if (!cancelled) setSearchResults([])
      }
    }, 300)
    return () => { cancelled = true; clearTimeout(timer) }
  }, [repo.id, repo.selectedBranch, search, searchAllRefs])

  const listHasMore = searchResults !== null ? searchHasMore : commitsHasMore

  // Load the next page when the sentinel under the list scrolls into view.
  useEffect(() => {
    const root = commitListRef.current
    const target = commitSentinelRef.current
    if (!root || !target || !listHasMore) return
    const observer = new IntersectionObserver((entries) => {
      if (entries.some((e) => e.isIntersecting)) loadMoreCommits()
    }, { root, rootMargin: '200px' })
    observer.observe(target)
    return () => observer.disconnect()
  }, [loadMoreCommits, listHasMore, repo.id])

  // Memoized so the graph below only recomputes when the list really changes.
  const allCommitsRaw = useMemo(
    () => (searchResults !== null ? searchResults : extraCommits.length ? [...(repo.commits || []), ...extraCommits] : (repo.commits || [])),
    [searchResults, extraCommits, repo.commits],
  )
  const allCommits = allCommitsRaw
  // Read by CommitRow's "Interactive rebase from here" action, so rows need not be rebuilt per render.
  const allCommitsRef = useRef(allCommits)
  useEffect(() => { allCommitsRef.current = allCommits })
  // Stable wrapper so memoized commit rows are not re-rendered by each new run() identity.
  const runRef = useRef(run)
  useEffect(() => { runRef.current = run })
  const stableRun = useCallback((...args) => runRef.current(...args), [])
  // Lanes only make sense for the plain branch log, not for filtered search results.
  const graph = useMemo(() => (searchResults === null ? computeGraph(allCommitsRaw) : null), [searchResults, allCommitsRaw])
  const graphWidth = graph ? Math.max(1, ...graph.map((g) => Math.max(g.before.length, g.after.length, g.col + 1))) : 0

  function startResize(e) {
    e.preventDefault()
    const startX = e.clientX
    const startWidth = treeWidth
    const maxWidth = Math.max((columnsRef.current?.offsetWidth ?? 1200) - 260, 260)

    // One width update per animation frame; the latest mouse position wins.
    let frame = 0
    let lastX = startX
    const widthFor = (x) => Math.min(Math.max(startWidth + x - startX, 200), maxWidth)
    function onMove(ev) {
      lastX = ev.clientX
      if (!frame) frame = requestAnimationFrame(() => { frame = 0; setTreeWidth(widthFor(lastX)) })
    }
    function onUp() {
      stopResize.current?.()
      setTreeWidth((w) => { localStorage.setItem('gitTreeWidth', String(w)); return w })
    }
    stopResize.current = () => {
      window.removeEventListener('mousemove', onMove)
      window.removeEventListener('mouseup', onUp)
      if (frame) {
        // Apply the last pending position before the width is saved.
        cancelAnimationFrame(frame)
        frame = 0
        setTreeWidth(widthFor(lastX))
      }
      stopResize.current = null
    }
    window.addEventListener('mousemove', onMove)
    window.addEventListener('mouseup', onUp)
  }

  // Drop an in-progress resize drag if the page unmounts before the mouse is released.
  useEffect(() => () => stopResize.current?.(), [])

  // Reset the filter box when switching repos.
  useEffect(() => { setFilter(repo.filter || '') }, [repo.id])

  function onFilterChange(value) {
    setFilter(value)
    clearTimeout(filterTimer.current)
    filterTimer.current = setTimeout(() => {
      run(() => gitApi.setFilter(repo.id, value))
    }, 250)
  }

  function toggleFolder(node) {
    run(() => gitApi.setExpanded(repo.id, node.fullPath, !node.isExpanded))
  }

  // Collapsed ancestor folders of a branch, or null if the branch is not in the tree.
  function ancestorsOf(name, nodes, acc = []) {
    for (const node of nodes || []) {
      if (node.kind === 'branch') {
        if (node.branch && node.branch.name === name) return acc
      } else if (node.kind === 'folder') {
        const found = ancestorsOf(name, node.children, [...acc, node])
        if (found) return found
      }
    }
    return null
  }

  async function revealCurrentBranch() {
    const name = repo.checkedOutBranch
    if (!name) return
    setPendingReveal(name)

    // If the filter hides the branch, clear it so the row can exist.
    if (filter && !name.toLowerCase().includes(filter.toLowerCase())) {
      setFilter('')
      await run(() => gitApi.setFilter(repo.id, ''))
    }

    for (const folder of ancestorsOf(name, repo.tree) || []) {
      if (!folder.isExpanded && folder.fullPath) {
        await run(() => gitApi.setExpanded(repo.id, folder.fullPath, true))
      }
    }

    await run(() => gitApi.selectBranch(repo.id, name))
  }

  // Scroll the revealed branch into view once it has rendered.
  useEffect(() => {
    if (!pendingReveal) return
    const container = branchScrollRef.current
    if (!container) return
    const row = container.querySelector(`[data-branch="${CSS.escape(pendingReveal)}"]`)
    if (!row) return
    row.scrollIntoView({ block: 'nearest' })
    setPendingReveal(null)
  }, [pendingReveal, repo.tree])

  return (
    <div className="git-repo-body">
      {(repo.conflictedFiles || []).length > 0 && (
        <div className="section">
          <div className="section-title"><span>Conflicts ({repo.conflictedFiles.length})</span></div>
          {repo.conflictedFiles.map((path) => (
            <div key={path} className="flex gap-8">
              <span className="mono">{path}</span>
              <button className="btn btn-ghost btn-sm" disabled={busy}
                      onClick={() => confirmThen(`${repo.oursLabel} for '${path}'? The other side's changes to this file are discarded.`, repo.oursLabel, () => run(() => gitApi.resolveConflict(repo.id, path, 'ours')))}>{repo.oursLabel}</button>
              <button className="btn btn-ghost btn-sm" disabled={busy}
                      onClick={() => confirmThen(`${repo.theirsLabel} for '${path}'? The other side's changes to this file are discarded.`, repo.theirsLabel, () => run(() => gitApi.resolveConflict(repo.id, path, 'theirs')))}>{repo.theirsLabel}</button>
              <button className="btn btn-ghost btn-sm" disabled={busy} title="Stage the file as it is now, after editing out the conflict markers"
                      onClick={() => run(() => gitApi.resolveConflict(repo.id, path, null))}>Mark resolved</button>
            </div>
          ))}
        </div>
      )}

      {repo.isInOperation && (
        <div className="operation-banner">
          <>
            <span><b>{repo.operationLabel}</b> in progress -- checkout and other branch actions are blocked until this is finished.</span>
            <div className="flex gap-8">
              {repo.showSkipButton && (
                <button className="btn btn-secondary btn-sm" disabled={busy}
                        onClick={() => run(() => gitApi.skipOperation(repo.id))}>Skip</button>
              )}
              {repo.showContinueButton && (
                <button className="btn btn-secondary btn-sm" disabled={busy}
                        onClick={() => run(() => gitApi.continueOperation(repo.id))}>Continue</button>
              )}
              <button className="btn btn-danger btn-sm" disabled={busy}
                      onClick={() => confirmThen(`Abort the ${repo.operationLabel} and return to where you started?`, 'Abort',
                        () => run(() => gitApi.abortOperation(repo.id)))}>Abort</button>
            </div>
          </>
        </div>
      )}

      <div className="git-repo-head">
        <div className="git-repo-path">
          <div className="field">
            <input key={repo.id} defaultValue={repo.repositoryDir} disabled={busy}
                   onBlur={(e) => { if (e.target.value !== repo.repositoryDir) run(() => gitApi.setDirectory(repo.id, e.target.value)) }}
                   onKeyDown={(e) => { if (e.key === 'Enter') e.target.blur() }} />
          </div>
        </div>
        <div className="flex gap-8">
          <button className="btn btn-secondary btn-sm btn-icon" disabled={busy} title="Rename tab" aria-label="Rename tab"
                  onClick={() => setDialog(<PromptDialog title="Rename tab" label="Tab name" initial={repo.name}
                    onSubmit={(v) => { setDialog(null); run(() => gitApi.renameRepo(repo.id, v)) }} onClose={() => setDialog(null)} />)}><Pencil /></button>
          <button className="btn btn-secondary btn-sm btn-icon" disabled={busy || !repo.isValid} title="Open folder" aria-label="Open folder"
                  onClick={() => run(() => gitApi.openDirectory(repo.id))}><FolderOpen /></button>
          <button className="btn btn-secondary btn-sm btn-icon" disabled={busy || !repo.isValid} title="Remotes" aria-label="Remotes"
                  onClick={() => setDialog(<RemotesDialog repo={repo} run={run} onClose={() => setDialog(null)} />)}><Globe /></button>
          <button className="btn btn-secondary btn-sm btn-icon" disabled={busy || !repo.isValid} title="Worktrees" aria-label="Worktrees"
                  onClick={() => setDialog(<WorktreesDialog repo={repo} run={run} onClose={() => setDialog(null)} />)}><GitFork /></button>
          <button className="btn btn-secondary btn-sm btn-icon" disabled={busy || !repo.isValid} title="Submodules" aria-label="Submodules"
                  onClick={() => setDialog(<SubmodulesDialog repo={repo} run={run} onClose={() => setDialog(null)} />)}><Boxes /></button>
          <button className="btn btn-secondary btn-sm btn-icon" disabled={busy || !repo.isValid || reflogLoading} title="Reflog" aria-label="Reflog"
                  onClick={async () => {
                    setReflogLoading(true)
                    try {
                      const r = await gitApi.reflog(repo.id)
                      setDialog(<ReflogDialog repo={repo} entries={r.entries || []} run={run} onClose={() => setDialog(null)} />)
                    } catch (e) { toast(e.message, 'error') } finally { setReflogLoading(false) }
                  }}><History /></button>
        </div>
        {!repo.isValid && <p className="text-error">This path is not a git repository.</p>}
      </div>

      {repo.isValid && (
        <div className="git-columns" ref={columnsRef}
             style={{ gridTemplateColumns: `${treeWidth}px 8px 1fr` }}>
          <div className="section">
            <div className="current-branch-name">
              {repo.isDetached ? 'Detached HEAD' : (repo.checkedOutBranch || repo.selectedBranch || '--')}
            </div>
            <div className="section-title">
              <div className="flex gap-8 items-center git-branch-toolbar">
                <input className="git-filter" value={filter} placeholder="Filter…"
                       onChange={(e) => onFilterChange(e.target.value)} />
                <button className="btn btn-ghost btn-icon btn-sm" disabled={busy}
                        title={allExpanded ? 'Collapse all' : 'Expand all'}
                        onClick={() => {
                          const next = !allExpanded
                          setAllExpanded(next)
                          run(() => gitApi.setAllExpanded(repo.id, next))
                        }}>
                  {allExpanded ? <ChevronsDownUp /> : <ChevronsUpDown />}
                </button>
                <button className="btn btn-ghost btn-icon btn-sm"
                        disabled={busy || !repo.checkedOutBranch}
                        title="Select current branch"
                        onClick={() => {
                          if (repo.checkedOutBranch) revealCurrentBranch()
                        }}>
                  <GitBranch />
                </button>
              </div>
            </div>

            <BranchActions repo={repo} busy={busy} run={run} />

            <div className="git-branch-scroll" ref={branchScrollRef}>
            {repo.pinned.length > 0 && (

              <div className="pinned-block">
                <div className="pinned-title">Pinned</div>
                {repo.pinned.map((b) => (
                  <BranchRow key={'pin-' + b.name} repo={repo} branch={b} busy={busy} run={run}
                              setDialog={setDialog} onCheckout={() => run(() => gitApi.checkout(repo.id, b.name))} />
                ))}
              </div>
            )}

            <div className="tree">

              {repo.tree.map((node) => (
                <TreeNode key={node.key || node.fullPath || node.name} node={node} repo={repo} busy={busy}
                            run={run} setDialog={setDialog} toggleFolder={toggleFolder} />
              ))}
            </div>
            </div>
            <ChangesPanel tab={changesTab} setTab={setChangesTab} branchName={repo.checkedOutBranch}
                          workingFiles={workingFiles} commitFiles={commitFiles} commitId={selCommit} onOpen={openDiff}
                          onDiscard={(f) => confirmThen(
                            f.status === '?'
                              ? `Delete untracked '${f.path}'? This cannot be undone.`
                              : `Discard changes to '${f.path}'? This cannot be undone.`,
                            'Discard', () => run(() => gitApi.discard(repo.id, [f.path])))} />
          </div>

          <div className="git-resizer" onMouseDown={startResize} title="Drag to resize" />

          <div className="section">
            <div className="git-doc-head">
              <div className="tabs git-col-tabs">
                <button className={`tab${activeDoc === 'commits' ? ' active' : ''}`} onClick={() => setActiveDoc('commits')}>
                  Commits on {repo.selectedBranch || '--'}
                </button>
                {docTabs.map((t) => (
                  <button key={t.key} className={`tab${activeDoc === t.key ? ' active' : ''}`} title={t.file.path}
                          onClick={() => setActiveDoc(t.key)}
                          onMouseDown={(e) => { if (e.button === 1) { e.preventDefault(); closeDiff(t.key) } }}>
                    <span className="mono">{baseName(t.file.path)}</span>
                    <span className="tab-close" title="Close"
                          onClick={(e) => { e.stopPropagation(); closeDiff(t.key) }}><X /></span>
                  </button>
                ))}
              </div>
              {activeDoc === 'commits' && (
                <button className="btn btn-ghost btn-icon btn-sm" title={`Dates: ${dateMode} — click to switch`}
                        onClick={toggleDateMode}><Clock /></button>
              )}
            </div>

            {activeDoc === 'commits' ? (
              <div className="git-doc-body">
                <div className="commit-search">
                  <input className="input" value={search} placeholder="Search message, hash or author:name"
                         onChange={(e) => setSearch(e.target.value)} />
                  <label className="text-secondary">
                    <input type="checkbox" checked={searchAllRefs} onChange={(e) => setSearchAllRefs(e.target.checked)} /> All refs
                  </label>
                </div>
                <div className="commit-list" ref={commitListRef}>
                  {allCommits.map((c, i) => (
                    <MemoCommitRow key={c.id} repo={repo} commit={c} busy={busy} run={stableRun} setDialog={setDialog} toast={toast} dateMode={dateMode}
                                   graph={graph?.[i]} graphWidth={graphWidth} index={i} allCommitsRef={allCommitsRef}
                                   selected={c.id === selCommit} onSelect={setSelectedCommitId} />
                  ))}
                  {allCommits.length === 0 && <p className="text-secondary">No commits.</p>}
                  {listHasMore && <div ref={commitSentinelRef} className="commit-sentinel" />}
                  {commitsLoading && <p className="text-secondary commit-loading">Loading more…</p>}
                </div>
              </div>
            ) : (
              docTabs.filter((t) => t.key === activeDoc).map((t) => (
                <div key={t.key} className="git-doc-body">
                  <Suspense fallback={null}>
                    <FileDiffView repoId={repo.id} mode={t.mode} commit={t.commit} file={t.file} />
                  </Suspense>
                </div>
              ))
            )}
          </div>
        </div>
      )}
    </div>
  )
}


function baseName(path) {
  return path.split('/').pop() || path
}

// Finds a branch node in the tree (Stashes/Tags/Remote folders are skipped by the walk).
function findBranch(nodes, name) {
  for (const node of nodes || []) {
    if (node.kind === 'branch' && node.branch && node.branch.name === name) return node.branch
    if (node.kind === 'folder') {
      const found = findBranch(node.children, name)
      if (found) return found
    }
  }
  return null
}

// The Changes panel: two tabs, the current branch's working changes and the selected commit's files.
// Double-clicking a file opens its diff as a tab in the right column.
function ChangesPanel({ tab, setTab, branchName, workingFiles, commitFiles, commitId, onOpen, onDiscard }) {
  const files = tab === 'working' ? workingFiles : commitFiles
  return (
    <div className="git-changes">
      <div className="tabs git-changes-tabs">
        <button className={`tab${tab === 'working' ? ' active' : ''}`} onClick={() => setTab('working')}
                title={branchName ? `Changes on ${branchName}` : 'Changes'}>
          Current branch{workingFiles ? ` (${workingFiles.length})` : ''}
        </button>
        <button className={`tab${tab === 'commit' ? ' active' : ''}`} onClick={() => setTab('commit')}
                title={commitId ? `Changes in ${commitId.slice(0, 7)}` : 'Changes in selected commit'}>
          Selected commit{commitId ? ` ${commitId.slice(0, 7)}` : ''}
        </button>
      </div>
      <div className="git-changes-list">
        {files === null && <div className="diff-empty">Loading…</div>}
        {files?.length === 0 && <div className="diff-empty">No changes.</div>}
        {(files || []).map((f) => (
          <div key={f.path} className="changes-row" title={`${f.path} — double-click to open diff`}
               onDoubleClick={() => onOpen(f, tab === 'working' ? 'working' : 'commit')}>
            <span className={`diff-status diff-status-${f.status}`}>{f.status}</span>
            <span className="changes-row-path">{f.path}</span>
            <span className="changes-row-counts mono">
              {f.binary ? 'bin' : f.status === '?' ? 'new' : `+${f.additions} −${f.deletions}`}
            </span>
            {tab === 'working' && (
              <button className="btn btn-ghost btn-sm btn-icon changes-row-discard" title={f.status === '?' ? 'Delete untracked file' : 'Discard changes'}
                      onClick={(e) => { e.stopPropagation(); onDiscard(f) }}><RotateCcw /></button>
            )}
          </div>
        ))}
      </div>
    </div>
  )
}

// Mirrors GitChangeType (Smoke.Common). Accepts the name ("Modified"), the
// staged variant ("ModifiedStaged") and the numeric enum value, so the popup
// can never disagree with the server-computed badge text.
const STATUS_LETTERS = {
  modified: 'M', added: 'A', deleted: 'D', renamed: 'R', copied: 'C',
  typechanged: 'T', unmerged: 'U', untracked: '?', ignored: '!',
}
const STATUS_LETTERS_BY_INDEX = ['', 'M', 'A', 'D', 'R', 'C', '?', '!', 'T', 'U', 'M', 'A', 'D', 'R', 'C', 'T']

function statusLetter(status) {
  if (typeof status === 'number') return STATUS_LETTERS_BY_INDEX[status] || '?'
  const key = String(status).replace(/staged$/i, '').toLowerCase()
  return STATUS_LETTERS[key] || '?'
}
const STATUS_LABELS = {
  M: 'Modified', A: 'Added', D: 'Deleted', R: 'Renamed', C: 'Copied',
  T: 'Type changed', U: 'Conflict', '?': 'Untracked', '!': 'Ignored',
}

function summarizeChanges(changes) {
  const byLetter = new Map()
  for (const c of changes) {
    const letter = statusLetter(c.status)
    const row = byLetter.get(letter) || { letter, staged: 0, unstaged: 0 }
    if (c.isStaged) row.staged += 1
    else row.unstaged += 1
    byLetter.set(letter, row)
  }
  return [...byLetter.values()].sort((a, b) => a.letter.localeCompare(b.letter))
}

// Tooltip positioning: align to the badge's left edge, prefer sitting above it,
// flip below when there is no room, and clamp inside the viewport. Measured from
// the rendered popup, so it is correct for a short table (unlike useMenuPosition,
// which assumes a tall, right-aligned menu).
function useTooltipPosition(anchorRef, open) {
  const popupRef = useRef(null)
  const [pos, setPos] = useState(null)

  useEffect(() => {
    if (!open) { setPos(null); return }
    const anchor = anchorRef.current
    const popup = popupRef.current
    if (!anchor || !popup) return
    const r = anchor.getBoundingClientRect()
    const w = popup.offsetWidth
    const h = popup.offsetHeight
    const margin = 8
    const left = Math.max(margin, Math.min(r.left, window.innerWidth - w - margin))
    const above = r.top - h - 6
    const top = above >= margin ? above : Math.min(r.bottom + 6, window.innerHeight - h - margin)
    setPos({ top, left })
  }, [open, anchorRef])

  return { pos, popupRef }
}

function ChangesBadge({ branch }) {
  const [open, setOpen] = useState(false)
  const anchorRef = useRef(null)
  const closeTimer = useRef(null)
  const { pos, popupRef } = useTooltipPosition(anchorRef, open)
  const changes = branch.changes || []
  const rows = summarizeChanges(changes)
  const fileCount = new Set(changes.map((c) => c.path)).size

  function enter() {
    clearTimeout(closeTimer.current)
    setOpen(true)
  }

  function leave() {
    clearTimeout(closeTimer.current)
    closeTimer.current = setTimeout(() => setOpen(false), 150)
  }

  return (
    <span className="changes-badge-wrap" onMouseEnter={enter} onMouseLeave={leave}>
      <span ref={anchorRef} className="changes-badge">{branch.changesDescription}</span>
      {open && (
        <div ref={popupRef} className="menu menu-anchored changes-popup"
             style={{ top: pos ? pos.top : 0, left: pos ? pos.left : 0, visibility: pos ? 'visible' : 'hidden' }}>
          <div className="changes-popup-title">{fileCount} changed file{fileCount === 1 ? '' : 's'}</div>
          <table className="changes-table">
            <thead>
              <tr><th>Type</th><th className="num">Staged</th><th className="num">Unstaged</th></tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.letter}>
                  <td>{r.letter} - {STATUS_LABELS[r.letter]}</td>
                  <td className="num">{r.staged || '-'}</td>
                  <td className="num">{r.unstaged || '-'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </span>
  )
}

function containerIcon(node) {
  if (!node) return null
  if (node.name === 'Stashes') return <Archive />
  if (node.name === 'Tags') return <Tag />
  if (node.name === 'Remote') return <Cloud />
  return null
}

function TreeNode({ node, repo, busy, run, setDialog, toggleFolder }) {
  if (node.kind === 'folder') {
    // Only the real branch tree (not Stashes/Tags/Remote) offers bulk delete.
    const branchNames = collectBranchNames(node)
    const showDelete = branchNames.length > 0 && node.fullPath && !node.fullPath.startsWith('\u0001') && node.fullPath !== 'Remote'

    return (
      <div className="tree-node">
        <div className="tree-row folder" onClick={() => toggleFolder(node)}>
          {node.isExpanded ? <ChevronDown /> : <ChevronRight />}
          {containerIcon(node) || (node.isExpanded ? <FolderOpen /> : <Folder />)}
          <span>{node.name}</span>
          {showDelete && (
            <div className="row-actions always" onClick={(e) => e.stopPropagation()}>
              <button className="btn btn-ghost btn-icon btn-sm btn-danger" disabled={busy} title="Delete branches in this folder"
                      onClick={() => setDialog(<DeleteFolderDialog repo={repo} folder={node} branches={branchNames}
                        run={run} onClose={() => setDialog(null)} />)}><Trash2 /></button>
            </div>
          )}
        </div>
        {node.isExpanded && (
          <div className="tree-children">
            {node.children.map((child) => (
              <TreeNode key={child.key || child.fullPath || child.name} node={child} repo={repo} busy={busy}
                          run={run} setDialog={setDialog} toggleFolder={toggleFolder} />
            ))}
          </div>
        )}
      </div>
    )
  }

  if (node.kind === 'branch') {
    const b = node.branch
    return (
      <BranchRow repo={repo} branch={b} busy={busy} run={run} setDialog={setDialog}
                 onCheckout={() => run(() => gitApi.checkout(repo.id, b.name))} />
    )
  }

  if (node.kind === 'stash') {
    const s = node.stash
    return (
      <div className="tree-row leaf">
        <Archive />
        <span className="tree-label">{s.message}</span>
        <div className="row-actions always">
          <button className="btn btn-ghost btn-icon btn-sm" disabled={busy} title="Apply"
                  onClick={() => confirmThen(`Apply stash '${s.message}'?`, 'Apply Stash', () => run(() => gitApi.stashApply(repo.id, s.ref)))}><Download /></button>
          <button className="btn btn-ghost btn-icon btn-sm" disabled={busy} title="Pop"
                  onClick={() => confirmThen(`Apply and remove stash '${s.message}'?`, 'Pop Stash', () => run(() => gitApi.stashPop(repo.id, s.ref)))}><Play /></button>
          <button className="btn btn-ghost btn-icon btn-sm btn-danger" disabled={busy} title="Drop"
                  onClick={() => confirmThen(`Permanently delete stash '${s.message}'? This cannot be undone.`, 'Drop Stash', () => run(() => gitApi.stashDrop(repo.id, s.ref)))}><Trash2 /></button>
        </div>
      </div>
    )
  }

  if (node.kind === 'tag') {
    const t = node.tag
    return (
      <div className="tree-row leaf">
        <Tag />
        <span className="tree-label mono">{t.name}</span>
        <span className="text-secondary tree-sub">{t.subject}</span>
        <div className="row-actions always">
          <button className="btn btn-ghost btn-icon btn-sm" disabled={busy} title="Push"
                  onClick={() => run(() => gitApi.pushTag(repo.id, t.name))}><Upload /></button>
          <button className="btn btn-ghost btn-icon btn-sm btn-danger" disabled={busy} title="Delete local"
                  onClick={() => confirmThen(`Delete local tag '${t.name}'?`, 'Delete Tag', () => run(() => gitApi.deleteTag(repo.id, t.name, true, false)))}><Trash2 /></button>
          <button className="btn btn-ghost btn-icon btn-sm btn-danger" disabled={busy} title="Delete remote"
                  onClick={() => confirmThen(`Delete tag '${t.name}' from origin?`, 'Delete Remote Tag', () => run(() => gitApi.deleteTag(repo.id, t.name, false, true)))}><Cloud /></button>
        </div>
      </div>
    )
  }

  if (node.kind === 'remote') {
    const name = node.remoteBranchName
    return (
      <div className="tree-row leaf">
        <Cloud />
        <span className="tree-label">{node.name}</span>
        <div className="row-actions always">
          <button className="btn btn-ghost btn-icon btn-sm" disabled={busy} title="Checkout"
                  onClick={() => run(() => gitApi.checkoutRemote(repo.id, name))}><Check /></button>
          <button className="btn btn-ghost btn-icon btn-sm btn-danger" disabled={busy} title="Delete from origin"
                  onClick={() => confirmThen(`Delete '${name}' from origin? This cannot be undone.`, 'Delete Remote Branch', () => run(() => gitApi.deleteRemoteOnly(repo.id, name)))}><Trash2 /></button>
        </div>
      </div>
    )
  }

  return null
}

// Anchors a popup menu to the button that opened it, flipping up/left when it would overflow.
function useMenuPosition(anchorRef, open, width = 220) {
  const [pos, setPos] = useState(null)
  useEffect(() => {
    if (!open || !anchorRef.current) { setPos(null); return }
    const r = anchorRef.current.getBoundingClientRect()
    const estHeight = 280
    const left = Math.max(8, Math.min(r.right - width, window.innerWidth - width - 8))
    const below = r.bottom + 4
    const top = below + estHeight > window.innerHeight ? Math.max(8, r.top - estHeight - 4) : below
    setPos({ top, left, width })
  }, [open, anchorRef, width])
  return pos
}

function MenuPopup({ pos, onClose, children }) {
  if (!pos) return null
  return (
    <>
      <div className="menu-backdrop" onClick={onClose} />
      <div className="menu menu-anchored" style={{ top: pos.top, left: pos.left, minWidth: pos.width }}
           onClick={(e) => e.stopPropagation()}>
        {children}
      </div>
    </>
  )
}

// Icon-only row above the branch tree: common actions for the selected branch.
// Pull needs the branch checked out, as in the branch menu.
function BranchActions({ repo, busy, run }) {
  const selected = repo.selectedBranch ? findBranch(repo.tree, repo.selectedBranch) : null
  const remote = remoteNames(repo)[0]
  const isCurrent = !!selected?.isCheckedout
  return (
    <div className="git-branch-actions">
      <button className="btn btn-ghost btn-icon btn-sm" disabled={busy} title={`Fetch ${remote}`}
              onClick={() => run(() => gitApi.fetch(repo.id, remote))}><RefreshCw /></button>
      <button className="btn btn-ghost btn-icon btn-sm" disabled={busy || !isCurrent} title="Pull (merge)"
              onClick={() => run(() => gitApi.pull(repo.id, remote))}><Download /></button>
      <button className="btn btn-ghost btn-icon btn-sm" disabled={busy || !isCurrent} title="Pull (rebase)"
              onClick={() => run(() => gitApi.pullRebase(repo.id, remote))}><ArrowDownUp /></button>
      <button className="btn btn-ghost btn-icon btn-sm" disabled={busy || !selected} title={selected ? `Push ${selected.name}` : 'Push'}
              onClick={() => run(() => gitApi.push(repo.id, selected.name, false, remote))}><Upload /></button>
      <button className="btn btn-ghost btn-icon btn-sm" disabled={busy || !selected || isCurrent} title="Check out selected branch"
              onClick={() => run(() => gitApi.checkout(repo.id, selected.name))}><Check /></button>
    </div>
  )
}

function BranchRow({ repo, branch, busy, run, setDialog, onCheckout }) {
  const [open, setOpen] = useState(false)
  const anchorRef = useRef(null)
  const menuPos = useMenuPosition(anchorRef, open)
  const isSelected = repo.selectedBranch === branch.name
  return (
    <div className={`tree-row leaf selectable${branch.isCheckedout ? ' checkedout' : ''}${isSelected ? ' selected' : ''}`}
         data-branch={branch.name}
         onClick={() => { if (!isSelected) run(() => gitApi.selectBranch(repo.id, branch.name)) }}
         onDoubleClick={() => { if (!branch.isCheckedout) onCheckout() }}
         title={branch.isCheckedout ? 'Current branch' : 'Double-click to check out'}>
      <GitBranch className={branch.isCheckedout ? 'branch-current-icon' : ''} />
      <span className="tree-label" style={{ fontWeight: branch.isCheckedout ? 600 : 400 }}>{branch.name}</span>
      {branch.isCheckedout && <span className="current-badge">current</span>}
      {branch.hasRemote && <Cloud className="icon-muted" />}
      {(branch.aheadCount > 0 || branch.behindCount > 0) && (
        <span className="icon-muted" title={`${branch.aheadCount} ahead, ${branch.behindCount} behind upstream`}>
          {branch.aheadCount > 0 && `↑${branch.aheadCount}`}{branch.aheadCount > 0 && branch.behindCount > 0 && ' '}{branch.behindCount > 0 && `↓${branch.behindCount}`}
        </span>
      )}
      {branch.hasChanges && <ChangesBadge branch={branch} />}
      <div className="row-actions always">
        <button className="btn btn-ghost btn-icon btn-sm" disabled={busy} title={branch.isPinned ? 'Unpin' : 'Pin'}
                onClick={(e) => { e.stopPropagation(); run(() => gitApi.pinBranch(repo.id, branch.name, !branch.isPinned)) }}><Pin /></button>
        <button ref={anchorRef} className="btn btn-ghost btn-icon btn-sm" disabled={busy} title="More"
                onClick={(e) => { e.stopPropagation(); setOpen((o) => !o) }}>⋯</button>
      </div>

      {open && (
        <BranchMenu repo={repo} branch={branch} busy={busy} run={run} setDialog={setDialog} pos={menuPos} onClose={() => setOpen(false)} />
      )}
    </div>
  )
}

// Remotes to offer for fetch/pull/push: origin when the repo reports none.
function remoteNames(repo) {
  const names = (repo.remotes || []).map((r) => r.name)
  return names.length ? names : ['origin']
}

function remoteSuffix(repo, remote) {
  return remoteNames(repo).length > 1 ? ` (${remote})` : ''
}

function RemotesDialog({ repo, run, onClose }) {
  const [name, setName] = useState('')
  const [url, setUrl] = useState('')
  const ask = usePrompt()
  const act = (fn) => { onClose(); run(fn) }
  return (
    <Dialog title="Remotes" onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Close</button>
              <button className="btn btn-primary" disabled={!name.trim() || !url.trim()}
                      onClick={() => act(() => gitApi.addRemote(repo.id, name.trim(), url.trim()))}>Add remote</button>
            </>}>
      {(repo.remotes || []).length === 0 && <p className="text-secondary">No remotes.</p>}
      {(repo.remotes || []).map((r) => (
        <div key={r.name} className="field">
          <label>{r.name}</label>
          <span className="mono">{r.url}</span>
          <button className="btn btn-ghost btn-sm"
                  onClick={async () => {
                    const n = (await ask('Name', `Rename remote '${r.name}'`, { action: 'Rename', initial: r.name }))?.trim()
                    if (n && n !== r.name) act(() => gitApi.renameRemote(repo.id, r.name, n))
                  }}>Rename</button>
          <button className="btn btn-ghost btn-sm"
                  onClick={() => confirmThen(`Remove remote '${r.name}'?`, 'Remove Remote', () => act(() => gitApi.removeRemote(repo.id, r.name)))}>Remove</button>
        </div>
      ))}
      <Field label="New remote name">
        <input className="input" value={name} onChange={(e) => setName(e.target.value)} />
      </Field>
      <Field label="URL"><input className="input" value={url} onChange={(e) => setUrl(e.target.value)} /></Field>
    </Dialog>
  )
}

const REBASE_ACTIONS = ['pick', 'reword', 'squash', 'fixup', 'drop']

// Todo list for `git rebase -i`: oldest commit first, each with an action; reorder with the arrows.
function InteractiveRebaseDialog({ repo, base, commits, run, onClose }) {
  const [steps, setSteps] = useState(() => [...commits].reverse().map((c) => ({ id: c.id, shortId: c.shortId, subject: c.message, action: 'pick', message: c.message })))
  const update = (i, patch) => setSteps((s) => s.map((x, j) => (j === i ? { ...x, ...patch } : x)))
  const move = (i, d) => setSteps((s) => { const t = [...s]; [t[i], t[i + d]] = [t[i + d], t[i]]; return t })
  const first = steps.find((s) => s.action !== 'drop')
  const invalid = !first || first.action === 'squash' || first.action === 'fixup' || steps.some((s) => s.action === 'reword' && !s.message.trim())
  return (
    <Dialog title={`Interactive rebase onto ${base.shortId}`} onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
              <button className="btn btn-primary" disabled={invalid}
                      onClick={() => confirmThen('Rewrite these commits? Their ids change; pushing them afterwards needs a force push.', 'Rebase', () => {
                        onClose()
                        run(() => gitApi.interactiveRebase(repo.id, base.id, steps.map((s) => ({ action: s.action, commitId: s.id, message: s.action === 'reword' ? s.message : null }))))
                      })}>Start rebase</button>
            </>}>
      <p className="text-secondary">Oldest first. The first kept commit cannot be squash or fixup.</p>
      {steps.map((s, i) => (
        <div key={s.id} className="flex gap-8">
          <select value={s.action} onChange={(e) => update(i, { action: e.target.value })}>
            {REBASE_ACTIONS.map((a) => <option key={a} value={a}>{a}</option>)}
          </select>
          <span className="mono text-secondary">{s.shortId}</span>
          {s.action === 'reword'
            ? <input className="input" value={s.message} onChange={(e) => update(i, { message: e.target.value })} />
            : <span className="commit-message" style={s.action === 'drop' ? { textDecoration: 'line-through' } : undefined}>{s.subject}</span>}
          <button className="btn btn-ghost btn-icon btn-sm" disabled={i === 0} onClick={() => move(i, -1)}>↑</button>
          <button className="btn btn-ghost btn-icon btn-sm" disabled={i === steps.length - 1} onClick={() => move(i, 1)}>↓</button>
        </div>
      ))}
    </Dialog>
  )
}

// Linked worktrees and submodules, loaded when the dialog opens.
function WorktreesDialog({ repo, run, onClose }) {
  const [items, setItems] = useState(null)
  const [path, setPath] = useState('')
  const [branch, setBranch] = useState('')
  useEffect(() => { gitApi.worktrees(repo.id).then((r) => setItems(r.worktrees || [])).catch(() => setItems([])) }, [repo.id])
  const act = (fn) => { onClose(); run(fn) }
  return (
    <Dialog title="Worktrees" onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Close</button>
              <button className="btn btn-primary" disabled={!path.trim() || !branch.trim()}
                      onClick={() => act(() => gitApi.addWorktree(repo.id, path.trim(), branch.trim()))}>Add worktree</button>
            </>}>
      {items === null && <p className="text-secondary">Loading…</p>}
      {(items || []).map((w, i) => (
        <div key={w.path} className="flex gap-8">
          <span className="mono">{w.path}</span>
          <span className="text-secondary">{w.branch || 'detached'}</span>
          {i > 0 && <button className="btn btn-ghost btn-sm"
                             onClick={() => confirmThen(`Remove worktree '${w.path}'?`, 'Remove Worktree', () => act(() => gitApi.removeWorktree(repo.id, w.path)))}>Remove</button>}
        </div>
      ))}
      <div className="field"><label>New worktree folder</label><DirectoryPicker value={path} onChange={setPath} /></div>
      <Field label="Branch to check out">
        <input className="input" value={branch} onChange={(e) => setBranch(e.target.value)} />
      </Field>
    </Dialog>
  )
}

function SubmodulesDialog({ repo, run, onClose }) {
  const [items, setItems] = useState(null)
  useEffect(() => { gitApi.submodules(repo.id).then((r) => setItems(r.submodules || [])).catch(() => setItems([])) }, [repo.id])
  return (
    <Dialog title="Submodules" onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Close</button>
              <button className="btn btn-primary" disabled={!items?.length}
                      onClick={() => { onClose(); run(() => gitApi.updateSubmodules(repo.id), 'Submodules updated.') }}>Update all</button>
            </>}>
      {items === null && <p className="text-secondary">Loading…</p>}
      {items?.length === 0 && <p className="text-secondary">No submodules.</p>}
      {(items || []).map((m) => (
        <div key={m.path} className="flex gap-8">
          <span className="mono">{m.path}</span>
          <span className="mono text-secondary">{m.commitId.slice(0, 7)}</span>
          <span className="text-secondary">{m.state}</span>
        </div>
      ))}
    </Dialog>
  )
}

function openCompare(repo, base, target) {
  window.open(`/diff?repo=${encodeURIComponent(repo.id)}&mode=compare&base=${encodeURIComponent(base)}&commit=${encodeURIComponent(target)}`, '_blank', 'noopener')
}

// Offered only when the remote has commits the branch lacks, i.e. a plain push would be rejected.
function forcePushItem(branch, repo, run) {
  return ['Force push (with lease)…', () => confirmThen(
    `Overwrite '${branch.name}' on the remote with your local branch? It has ${branch.behindCount} commit(s) you don't have; they will be lost on the remote. The push is refused if someone else pushed in the meantime.`,
    'Force Push', () => run(() => gitApi.push(repo.id, branch.name, true)))]
}

function BranchMenu({ repo, branch, busy, run, setDialog, pos, onClose }) {
  const isCheckedout = branch.isCheckedout
  const canIntegrate = !isCheckedout

  const items = []
  if (!isCheckedout) {
    items.push(['Checkout', () => run(() => gitApi.checkout(repo.id, branch.name))])
  }
  items.push(['New branch from here…', () => setDialog(<NewBranchDialog repo={repo} run={run} startPoint={branch.name} onClose={() => { setDialog(null); onClose() }} />)])
  items.push(['Rename…', () => setDialog(<PromptDialog title="Rename branch" label={`New name for '${branch.name}'`} initial={branch.name}
    onSubmit={(v) => { setDialog(null); onClose(); run(() => gitApi.renameBranch(repo.id, branch.name, v)) }} onClose={() => setDialog(null)} />)])
  if (branch.hasRemote) {
    items.push(['Rename (and remote)…', () => setDialog(<PromptDialog title="Rename branch" label={`New name for '${branch.name}' (also renames the remote branch)`} initial={branch.name}
      onSubmit={(v) => { setDialog(null); onClose(); run(() => gitApi.renameBranch(repo.id, branch.name, v, true)) }} onClose={() => setDialog(null)} />)])
  }
  if (repo.canCreateMergeRequest && !isCheckedout) {
    items.push(['Create merge request…', () => setDialog(<CreateMergeRequestDialog repo={repo} branch={branch} run={run} onClose={() => { setDialog(null); onClose() }} />)])
  }

  if (isCheckedout) {
    for (const remote of remoteNames(repo)) {
      const at = remoteSuffix(repo, remote)
      items.push([`Fetch${at}`, () => run(() => gitApi.fetch(repo.id, remote))])
      items.push([`Pull (Merge)${at}`, () => run(() => gitApi.pull(repo.id, remote))])
      items.push([`Pull (Rebase)${at}`, () => run(() => gitApi.pullRebase(repo.id, remote))])
      items.push([`Push${at}`, () => run(() => gitApi.push(repo.id, branch.name, false, remote))])
    }
    if (branch.behindCount > 0) items.push(forcePushItem(branch, repo, run))
    if (branch.hasChanges) {
      items.push(['Commit…', () => setDialog(<CommitDialog repo={repo} branch={branch} run={run} onClose={() => { setDialog(null); onClose() }} />)])
      const pathsWhere = (predicate) => [...new Set(branch.changes.filter(predicate).map((c) => c.path))]
      const stagePicker = (title, verb, paths, action) => setDialog(<PathPickerDialog title={title} verb={verb} paths={paths}
        onSubmit={(picked) => { setDialog(null); onClose(); run(() => action(repo.id, picked)) }} onClose={() => setDialog(null)} />)
      const unstaged = pathsWhere((c) => c.isUnstaged)
      const staged = pathsWhere((c) => c.isStaged)
      if (unstaged.length > 0) items.push(['Stage…', () => stagePicker('Stage files', 'Stage', unstaged, gitApi.stage)])
      if (staged.length > 0) items.push(['Unstage…', () => stagePicker('Unstage files', 'Unstage', staged, gitApi.unstage)])
      items.push(['Uncommit', () => run(() => gitApi.uncommit(repo.id))])
      items.push(['Open diff viewer', () => window.open(`/diff?repo=${encodeURIComponent(repo.id)}&mode=working`, '_blank', 'noopener')])
      items.push(['Discard…', () => setDialog(<PathPickerDialog title="Discard changes" verb="Discard"
        paths={branch.changes.map((c) => c.path)}
        onSubmit={(paths) => { setDialog(null); onClose(); run(() => gitApi.discard(repo.id, paths)) }} onClose={() => setDialog(null)} />)])
      items.push(['Stash…', () => setDialog(<PromptDialog title="Stash Changes" label="Message (optional)" allowEmpty
        onSubmit={(v) => { setDialog(null); onClose(); run(() => gitApi.stashSave(repo.id, v)) }} onClose={() => setDialog(null)} />)])
      items.push(['Clean untracked…', () => cleanFlow(repo, run, setDialog, onClose)])
      items.push(['Export…', () => setDialog(<ExportDialog repo={repo} run={run} onClose={() => { setDialog(null); onClose() }} />)])
    }
  } else {
    items.push(['Compare with current', () => openCompare(repo, repo.checkedOutBranch || 'HEAD', branch.name)])
    items.push(['Merge into current', () => confirmThen(`Merge '${branch.name}' into the current branch?`, 'Merge', () => run(() => gitApi.merge(repo.id, branch.name)))])
    items.push(['Squash merge into current…', () => setDialog(<SquashMergeDialog repo={repo} branch={branch} run={run} onClose={() => { setDialog(null); onClose() }} />)])
    items.push(['Rebase current onto this', () => confirmThen(`Fetch and rebase the current branch onto '${branch.name}'?`, 'Rebase', () => run(() => gitApi.rebase(repo.id, branch.name)))])
    for (const remote of remoteNames(repo))
      items.push([`Push${remoteSuffix(repo, remote)}`, () => run(() => gitApi.push(repo.id, branch.name, false, remote))])
    if (branch.behindCount > 0) items.push(forcePushItem(branch, repo, run))
    items.push(['Set upstream…', () => setDialog(<PromptDialog title="Set Upstream" label={`Upstream ref for '${branch.name}'`} initial={`origin/${branch.name}`}
      onSubmit={(v) => { setDialog(null); onClose(); run(() => gitApi.setUpstream(repo.id, branch.name, v)) }} onClose={() => setDialog(null)} />)])
  }

  items.push(['Copy branch name', () => copyText(branch.name)])
  items.push(['Delete…', () => setDialog(<DeleteBranchDialog repo={repo} branch={branch} run={run} onClose={() => { setDialog(null); onClose() }} />)])

  return (
    <MenuPopup pos={pos} onClose={onClose}>
      {items.map(([label, fn], i) => (
        <button key={i} className={`menu-item${label.startsWith('Delete') || label.startsWith('Discard') ? ' danger' : ''}`}
                disabled={busy} onClick={() => { fn(); if (label !== 'New branch from here…') onClose() }}>{label}</button>
      ))}
    </MenuPopup>
  )
}

// Assigns each commit (newest first) a lane. `lanes` holds the commit id each lane is waiting for;
// a row records the lanes before it, its own column, and where its parents go.
function computeGraph(commits) {
  const lanes = []
  return commits.map((c) => {
    const before = [...lanes]
    let col = lanes.indexOf(c.id)
    if (col < 0) { col = lanes.indexOf(null); if (col < 0) col = lanes.length }
    // Other lanes waiting for this same commit merge into it here.
    const merging = []
    lanes.forEach((id, i) => { if (id === c.id && i !== col) { merging.push(i); lanes[i] = null } })
    const parents = c.parents || []
    lanes[col] = parents[0] ?? null
    const parentCols = []
    parents.slice(1).forEach((p) => {
      let i = lanes.indexOf(p)
      if (i < 0) { i = lanes.indexOf(null); if (i < 0) i = lanes.length; lanes[i] = p }
      parentCols.push(i)
    })
    while (lanes.length && lanes[lanes.length - 1] === null) lanes.pop()
    return { before, after: [...lanes], col, merging, parentCols, hadIncoming: before[col] === c.id }
  })
}

const LANE_W = 12
const ROW_H = 24

function GraphCell({ g, width }) {
  const x = (i) => i * LANE_W + LANE_W / 2
  const mid = ROW_H / 2
  return (
    <svg className="commit-graph" width={width * LANE_W} height={ROW_H} aria-hidden="true">
      {g.before.map((id, i) => id !== null && i !== g.col && !g.merging.includes(i) && (
        <line key={`t${i}`} x1={x(i)} y1={0} x2={x(i)} y2={ROW_H} stroke="currentColor" opacity="0.5" />
      ))}
      {g.hadIncoming && <line x1={x(g.col)} y1={0} x2={x(g.col)} y2={mid} stroke="currentColor" opacity="0.5" />}
      {g.merging.map((i) => <line key={`m${i}`} x1={x(i)} y1={0} x2={x(g.col)} y2={mid} stroke="currentColor" opacity="0.5" />)}
      {g.after[g.col] != null && <line x1={x(g.col)} y1={mid} x2={x(g.col)} y2={ROW_H} stroke="currentColor" opacity="0.5" />}
      {g.parentCols.map((i) => <line key={`p${i}`} x1={x(g.col)} y1={mid} x2={x(i)} y2={ROW_H} stroke="currentColor" opacity="0.5" />)}
      <circle cx={x(g.col)} cy={mid} r={4} fill="var(--accent)" />
    </svg>
  )
}

function CommitRow({ repo, commit, busy, run, setDialog, toast, dateMode, graph, graphWidth, index, allCommitsRef, selected, onSelect }) {
  const [open, setOpen] = useState(false)
  const anchorRef = useRef(null)
  const menuPos = useMenuPosition(anchorRef, open, 200)
  const getAbove = () => allCommitsRef.current.slice(0, index)
  return (
    <div className={`commit-row${selected ? ' selected' : ''}`} onClick={() => { if (!open) onSelect(commit.id) }}>
      {graph && <GraphCell g={graph} width={graphWidth} />}
      <span className="mono text-secondary commit-hash">{commit.shortId}</span>
      {commit.isLocal && <Upload className="icon-warn" title="Not pushed to origin yet" />}
      <span className="commit-message" title={commit.message}>{commit.message}</span>
      <span className="text-secondary commit-author">{commit.authorName}</span>
      <span className="text-secondary commit-date">{formatCommitDate(commit.date, dateMode)}</span>
      <button ref={anchorRef} className="btn btn-ghost btn-icon btn-sm" disabled={busy} title="More"
              onClick={(e) => { e.stopPropagation(); setOpen((o) => !o) }}>⋯</button>
      {open && (
        <CommitMenu repo={repo} commit={commit} getAbove={getAbove} busy={busy} run={run} setDialog={setDialog} toast={toast} pos={menuPos} onClose={() => setOpen(false)} />
      )}
    </div>
  )
}

const MemoCommitRow = memo(CommitRow)

function CommitMenu({ repo, commit, getAbove, busy, run, setDialog, toast, pos, onClose }) {
  const canMutate = !repo.isInOperation
  const items = []
  if (canMutate) {
    items.push(['Checkout', () => run(() => gitApi.checkout(repo.id, commit.id), 'Checked out (detached HEAD).')])
    items.push(['Cherry-pick', () => confirmThen(`Cherry-pick commit ${commit.shortId}?`, 'Cherry-pick', () => run(() => gitApi.cherryPick(repo.id, commit.id)))])
    items.push(['Revert', () => confirmThen(`Revert commit ${commit.shortId}?`, 'Revert', () => run(() => gitApi.revert(repo.id, commit.id)))])
  }
  items.push(['New branch here…', () => setDialog(<NewBranchDialog repo={repo} run={run} startPoint={commit.id} onClose={() => { setDialog(null); onClose() }} />)])
  if (canMutate) {
    const above = getAbove ? getAbove() : []
    const onCurrentBranch = !repo.isDetached && repo.selectedBranch === repo.checkedOutBranch
    if (onCurrentBranch && above.length > 0 && above.every((c) => (c.parents || []).length <= 1))
      items.push(['Interactive rebase from here…', () => setDialog(<InteractiveRebaseDialog repo={repo} base={commit} commits={above} run={run} onClose={() => { setDialog(null); onClose() }} />)])
    items.push(['Reset (soft) to here', () => confirmThen(`Move the current branch to ${commit.shortId}? Later commits stay staged.`, 'Soft Reset', () => run(() => gitApi.reset(repo.id, commit.id, 'soft')))])
    items.push(['Reset (mixed) to here', () => confirmThen(`Move the current branch to ${commit.shortId}? Later changes stay in the working tree, unstaged.`, 'Mixed Reset', () => run(() => gitApi.reset(repo.id, commit.id, 'mixed')))])
    items.push(['Reset (hard) to here', () => confirmThen(`Move the current branch to ${commit.shortId}? This discards later commits and uncommitted changes.`, 'Hard Reset', () => run(() => gitApi.reset(repo.id, commit.id, 'hard')))])
  }
  items.push(['Create tag…', () => setDialog(<CreateTagDialog repo={repo} commit={commit} run={run} onClose={() => { setDialog(null); onClose() }} />)])
  items.push(['Open diff viewer', () => window.open(`/diff?repo=${encodeURIComponent(repo.id)}&mode=commit&commit=${encodeURIComponent(commit.id)}`, '_blank', 'noopener')])
  items.push(['Compare with HEAD', () => openCompare(repo, commit.id, 'HEAD')])
  items.push(['Copy hash', () => copyText(commit.id)])
  items.push(['Copy message', () => copyText(commit.message)])

  return (
    <MenuPopup pos={pos} onClose={onClose}>
      {items.map(([label, fn], i) => (
        <button key={i} className="menu-item" disabled={busy} onClick={() => { fn(); onClose() }}>{label}</button>
      ))}
    </MenuPopup>
  )
}

// --- Dialogs ---

function AddRepoDialog({ onCancel, onAdd, onInit, onClone }) {
  const [mode, setMode] = useState('open')
  const [dir, setDir] = useState('')
  const [url, setUrl] = useState('')
  const [name, setName] = useState('')
  const isClone = mode === 'clone'
  const canSubmit = dir.trim() && (!isClone || (url.trim() && name.trim()))
  const submit = () => {
    if (isClone) onClone(url.trim(), dir.trim(), name.trim())
    else if (mode === 'init') onInit(dir.trim())
    else onAdd(dir.trim())
  }
  return (
    <Dialog title="Add Repository" onClose={onCancel}
            footer={<>
              <button className="btn btn-secondary" onClick={onCancel}>Cancel</button>
              <button className="btn btn-primary" disabled={!canSubmit} onClick={submit}>{isClone ? 'Clone' : mode === 'init' ? 'Initialize' : 'Add'}</button>
            </>}>
      <Field label="Source">
        <select className="input" value={mode} onChange={(e) => setMode(e.target.value)}>
          <option value="open">Existing repository</option>
          <option value="clone">Clone from URL</option>
          <option value="init">New repository (git init)</option>
        </select>
      </Field>
      {isClone && (
        <>
          <Field label="Repository URL">
            <input className="input" value={url} onChange={(e) => setUrl(e.target.value)} />
          </Field>
          <Field label="Folder name">
            <input className="input" value={name} onChange={(e) => setName(e.target.value)} />
          </Field>
        </>
      )}
      <div className="field">
        <label>{isClone ? 'Clone into folder' : mode === 'init' ? 'Folder to initialize' : 'Repository folder'}</label>
        <DirectoryPicker value={dir} onChange={setDir} />
      </div>
    </Dialog>
  )
}

function NewBranchDialog({ repo, run, startPoint, onClose }) {
  const [name, setName] = useState('')
  return (
    <Dialog title="New branch" onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
              <button className="btn btn-primary" disabled={!name.trim()} onClick={() => { onClose(); run(() => gitApi.createBranch(repo.id, name.trim(), startPoint || null)) }}>Create</button>
            </>}>
      <Field label={<>Branch name {startPoint ? `(from '${startPoint}')` : '(from current HEAD)'}</>}>
        <input value={name} onChange={(e) => setName(e.target.value)} autoFocus />
      </Field>
    </Dialog>
  )
}

function PromptDialog({ title, label, initial = '', allowEmpty = false, onSubmit, onClose }) {
  const [value, setValue] = useState(initial)
  return (
    <Dialog title={title} onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
              <button className="btn btn-primary" disabled={!allowEmpty && !value.trim()} onClick={() => onSubmit(value.trim())}>OK</button>
            </>}>
      <Field label={label}>
        <input value={value} onChange={(e) => setValue(e.target.value)} autoFocus
               onKeyDown={(e) => { if (e.key === 'Enter') onSubmit(value.trim()) }} />
      </Field>
    </Dialog>
  )
}

function PathPickerDialog({ title, verb, paths, onSubmit, onClose }) {
  const [selected, setSelected] = useState(() => new Set(paths))

  function toggle(p) {
    setSelected((s) => {
      const next = new Set(s)
      if (next.has(p)) next.delete(p)
      else next.add(p)
      return next
    })
  }

  return (
    <Dialog title={title} onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
              <button className="btn btn-primary" disabled={selected.size === 0} onClick={() => onSubmit([...selected])}>{verb} {selected.size}</button>
            </>}>
      <div className="flex" style={{ flexDirection: 'column', gap: 6, maxHeight: 320, overflowY: 'auto' }}>
        {paths.map((p) => (
          <label key={p} className="flex gap-8 items-center">
            <input type="checkbox" checked={selected.has(p)} onChange={() => toggle(p)} />
            <span className="mono" style={{ fontSize: 12 }}>{p}</span>
          </label>
        ))}
      </div>
    </Dialog>
  )
}

function CommitDialog({ repo, branch, run, onClose }) {
  const [message, setMessage] = useState('')
  const [amend, setAmend] = useState(false)
  const [previousMessage, setPreviousMessage] = useState('')

  useEffect(() => {
    let live = true
    gitApi.lastCommitMessage(repo.id, branch.name)
      .then((r) => { if (live) setPreviousMessage(r?.message || '') })
      .catch(() => {})
    return () => { live = false }
  }, [repo.id, branch.name])

  function onAmendChange(checked) {
    setAmend(checked)
    // Prefill with the commit being folded into, without clobbering typed text.
    if (checked && !message.trim()) setMessage(previousMessage)
  }
  const paths = branch.changes.map((c) => c.path)
  const [selected, setSelected] = useState(() => new Set(paths))

  function toggle(p) {
    setSelected((s) => {
      const next = new Set(s)
      if (next.has(p)) next.delete(p)
      else next.add(p)
      return next
    })
  }

  return (
    <Dialog title={`Commit on ${branch.name}`} onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
              <button className="btn btn-primary" disabled={!message.trim() || selected.size === 0}
                      onClick={() => { onClose(); run(() => gitApi.commit(repo.id, message.trim(), amend, [...selected])) }}>Commit</button>
            </>}>
      <Field label="Message"><textarea value={message} onChange={(e) => setMessage(e.target.value)} autoFocus /></Field>
      <label className="flex gap-8 items-center mb-16">
        <input type="checkbox" checked={amend} onChange={(e) => onAmendChange(e.target.checked)} /> Amend last commit
      </label>
      <div className="section-title">Files</div>
      <div className="flex" style={{ flexDirection: 'column', gap: 6, maxHeight: 240, overflowY: 'auto' }}>
        {paths.map((p) => (
          <label key={p} className="flex gap-8 items-center">
            <input type="checkbox" checked={selected.has(p)} onChange={() => toggle(p)} />
            <span className="mono" style={{ fontSize: 12 }}>{p}</span>
          </label>
        ))}
      </div>
    </Dialog>
  )
}

function CreateTagDialog({ repo, commit, run, onClose }) {
  const [name, setName] = useState('')
  const [message, setMessage] = useState('')
  return (
    <Dialog title={`Create Tag on ${commit.shortId}`} onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
              <button className="btn btn-primary" disabled={!name.trim()}
                      onClick={() => { onClose(); run(() => gitApi.createTag(repo.id, name.trim(), message, commit.id)) }}>Create</button>
            </>}>
      <Field label="Tag name"><input value={name} onChange={(e) => setName(e.target.value)} autoFocus /></Field>
      <Field label="Message (optional, blank for a lightweight tag)">
        <input value={message} onChange={(e) => setMessage(e.target.value)} />
      </Field>
    </Dialog>
  )
}

function ReflogDialog({ repo, entries, run, onClose }) {
  return (
    <Dialog title="Reflog" onClose={onClose}>
      <p className="text-secondary">Checkout looks around on a detached HEAD; Reset moves the current branch here and discards later commits and uncommitted changes.</p>
      <div className="flex" style={{ flexDirection: 'column', gap: 6, maxHeight: 360, overflowY: 'auto' }}>
        {entries.length === 0 && <p className="text-secondary">No reflog entries.</p>}
        {entries.map((e) => (
          <div key={e.id + e.ref} className="flex gap-8 items-center">
            <span className="mono text-secondary">{e.shortId}</span>
            <span className="tree-label" style={{ flex: 1 }}>{e.message}</span>
            <button className="btn btn-secondary btn-sm" disabled={false}
                    onClick={() => { onClose(); run(() => gitApi.checkout(repo.id, e.id), 'Checked out (detached HEAD).') }}>Checkout</button>
            <button className="btn btn-danger btn-sm"
                    onClick={() => confirmThen(`Move the current branch to ${e.shortId}? This discards later commits and uncommitted changes.`, 'Reset Branch Here', () => { onClose(); run(() => gitApi.resetHard(repo.id, e.id)) })}>Reset</button>
          </div>
        ))}
      </div>
    </Dialog>
  )
}

function CreateMergeRequestDialog({ repo, branch, run, onClose }) {
  const [target, setTarget] = useState(repo.lastMergeRequestTargetBranch || '')
  return (
    <Dialog title={`Create merge request for '${branch.name}'`} onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
              <button className="btn btn-primary" disabled={!target.trim()}
                      onClick={() => { onClose(); run(() => gitApi.createMergeRequest(repo.id, branch.name, target.trim())) }}>Create</button>
            </>}>
      <Field label="Target branch">
        <input value={target} onChange={(e) => setTarget(e.target.value)} autoFocus />
      </Field>
    </Dialog>
  )
}

function DeleteFolderDialog({ repo, folder, branches, run, onClose }) {
  return (
    <Dialog title={`Delete branches in '${folder.fullPath}'`} onClose={onClose}>
      <p className="text-secondary">This folder contains {branches.length} branch(es). Choose what to delete.</p>
      <div className="flex" style={{ flexDirection: 'column', gap: 8 }}>
        <button className="btn btn-secondary"
                onClick={() => confirmThen(`Delete ${branches.length} branches in '${folder.fullPath}' locally?`, 'Delete branches', () => { onClose(); run(() => gitApi.deleteBranches(repo.id, branches, false, true, false)) })}>Delete local</button>
        <button className="btn btn-danger"
                onClick={() => confirmThen(`Delete ${branches.length} branches in '${folder.fullPath}' on origin? This cannot be undone.`, 'Delete branches', () => { onClose(); run(() => gitApi.deleteBranches(repo.id, branches, false, false, true)) })}>Delete remote</button>
        <button className="btn btn-secondary"
                onClick={() => confirmThen(`Force-delete ${branches.length} branches in '${folder.fullPath}' locally even if unmerged?`, 'Delete branches', () => { onClose(); run(() => gitApi.deleteBranches(repo.id, branches, true, true, false)) })}>Force delete local</button>
      </div>
    </Dialog>
  )
}

function SquashMergeDialog({ repo, branch, run, onClose }) {
  const [message, setMessage] = useState('')
  return (
    <Dialog title={`Squash merge '${branch.name}'`} onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
              <button className="btn btn-primary" disabled={!message.trim()}
                      onClick={() => { onClose(); run(() => gitApi.squashMerge(repo.id, branch.name, message.trim(), false, [])) }}>Squash merge</button>
            </>}>
      <p className="text-secondary">Stages the combined changes as a single commit, without bringing over the branch's individual history.</p>
      <Field label="Commit message">
        <textarea value={message} onChange={(e) => setMessage(e.target.value)} autoFocus />
      </Field>
    </Dialog>
  )
}

function DeleteBranchDialog({ repo, branch, run, onClose }) {
  const hasRemote = branch.hasRemote
  return (
    <Dialog title={`Delete '${branch.name}'`} onClose={onClose}>
      <p className="text-secondary">Choose what to delete.</p>
      <div className="flex" style={{ flexDirection: 'column', gap: 8 }}>
        <button className="btn btn-secondary" disabled={branch.isCheckedout}
                onClick={() => confirmThen(`Delete '${branch.name}' locally?`, 'Delete branch', () => { onClose(); run(() => gitApi.deleteBranch(repo.id, branch.name, false, true, false, null)) })}>Delete local</button>
        {hasRemote && (
          <button className="btn btn-danger"
                  onClick={() => confirmThen(`Delete '${branch.remoteName}' on origin?`, 'Delete branch', () => { onClose(); run(() => gitApi.deleteBranch(repo.id, branch.name, false, false, true, branch.remoteName)) })}>Delete remote</button>
        )}
        <button className="btn btn-secondary" disabled={branch.isCheckedout}
                onClick={() => confirmThen(`Force-delete '${branch.name}' locally even if unmerged?`, 'Delete branch', () => { onClose(); run(() => gitApi.deleteBranch(repo.id, branch.name, true, true, false, null)) })}>Force delete local</button>
      </div>
    </Dialog>
  )
}

function ExportDialog({ repo, run, onClose }) {
  return (
    <Dialog title="Export working changes" onClose={onClose}>
      <p className="text-secondary">Writes to your Desktop.</p>
      <div className="flex" style={{ flexDirection: 'column', gap: 8 }}>
        <button className="btn btn-secondary" onClick={() => { onClose(); run(() => gitApi.exportFiles(repo.id, false), 'Exported files to Desktop.') }}>Files (flat)</button>
        <button className="btn btn-secondary" onClick={() => { onClose(); run(() => gitApi.exportFiles(repo.id, true), 'Exported files to Desktop.') }}>Files (keep directory)</button>
        <button className="btn btn-secondary" onClick={() => { onClose(); run(() => gitApi.exportZip(repo.id), 'Exported zip to Desktop.') }}>Zip</button>
      </div>
    </Dialog>
  )
}

// --- helpers ---

function collectBranchNames(node) {
  const names = []
  for (const child of node.children || []) {
    if (child.kind === 'branch' && child.branch) names.push(child.branch.name)
    else if (child.children?.length) names.push(...collectBranchNames(child))
  }
  return names
}

function formatCommitDate(value, mode) {
  const d = new Date(value)
  if (Number.isNaN(d.getTime())) return '--'
  if (mode !== 'relative') return d.toLocaleString()
  const secs = Math.round((Date.now() - d.getTime()) / 1000)
  if (secs < 45) return 'just now'
  const mins = Math.round(secs / 60)
  if (mins < 60) return `${mins}m ago`
  const hours = Math.round(mins / 60)
  if (hours < 24) return `${hours}h ago`
  const days = Math.round(hours / 24)
  if (days < 30) return `${days}d ago`
  const months = Math.round(days / 30)
  if (months < 12) return `${months}mo ago`
  return `${Math.round(months / 12)}y ago`
}

function copyText(text) {
  navigator.clipboard?.writeText(text).catch(() => {})
}

// `label` names the button: the operation itself, such as "Hard Reset".
function confirmThen(message, label, action) {
  askConfirm(message, { action: label }).then((yes) => { if (yes) action() })
}

async function cleanFlow(repo, run, setDialog, onClose) {
  const r = await gitApi.cleanDryRun(repo.id)
  onClose()
  if (!r.paths?.length) {
    run(() => Promise.resolve({ failures: ['Nothing to clean -- no untracked files or directories.'] }))
    return
  }
  setDialog(<PathPickerDialog title="Clean untracked" verb="Clean" paths={r.paths}
    onSubmit={(paths) => { setDialog(null); run(() => gitApi.clean(repo.id, paths)) }} onClose={() => setDialog(null)} />)
}
