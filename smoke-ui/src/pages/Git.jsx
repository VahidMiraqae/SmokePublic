import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  ArrowDown, ArrowDownUp, ArrowUp, ChevronDown, ChevronsDownUp, ChevronsUpDown, Clock, FolderGit2, Globe, LocateFixed,
  Plus, RefreshCw, X,
} from 'lucide-react'
import { gitApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import EmptyState from '../components/EmptyState.jsx'
import ErrorText from '../components/ErrorText.jsx'
import ItemMenu from '../components/ItemMenu.jsx'
import Loading from '../components/Loading.jsx'
import { useMenu } from '../components/MenuPopup.jsx'
import PagePending from '../components/PagePending.jsx'
import PageShell from '../components/PageShell.jsx'
import SearchField from '../components/SearchField.jsx'
import { useVisibilityRefresh } from '../lib/useVisibilityRefresh.js'
import { useAsyncEffect } from '../lib/useAsyncEffect.js'
import { useWidth } from '../lib/useWidth.js'
import { BranchMenu, BranchRow, TreeNode } from './git/Branches.jsx'
import Changes from './git/Changes.jsx'
import { computeGraph, MemoCommitRow } from './git/Commits.jsx'
import {
  AddRepoDialog, FolderDialog, NewBranchDialog, PromptDialog, ReflogDialog, RemotesDialog, SubmodulesDialog, WorktreesDialog,
} from './git/dialogs.jsx'
import { baseName, confirmThen, remoteNames } from './git/shared.js'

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

  const selectRepo = (id) => { activeIdRef.current = id; setActiveRepo(null); setActiveId(id) }
  const worktree = view.parent === activeId ? view.path : null

  return (
    <PageShell
      title="Git"
      fill
      nav={state.repos.length > 0 && (
        <div className="repo-tabs">
          {state.repos.map((r, index) => (
            <span key={r.id} className={`repo-tab${r.id === activeId ? ' active' : ''}`} draggable
                  onDragStart={(e) => e.dataTransfer.setData('text/plain', r.id)}
                  onDragOver={(e) => e.preventDefault()}
                  onDrop={(e) => { e.preventDefault(); const from = e.dataTransfer.getData('text/plain'); if (from && from !== r.id) run(() => gitApi.moveRepo(from, index)) }}>
              <button aria-pressed={r.id === activeId} onClick={() => { if (r.id !== activeId) selectRepo(r.id) }}>{r.name || 'Untitled'}</button>
              <button className="repo-tab-close" title="Close" aria-label={`Close ${r.name || 'Untitled'}`}
                      onClick={() => confirmThen(`Close '${r.name || 'Untitled'}'? The folder stays as it is.`, 'Close', () => closeRepo(r.id))}><X /></button>
            </span>
          ))}
          <button className="btn btn-ghost btn-icon btn-sm" onClick={() => setAddOpen(true)} title="Add repository"><Plus /></button>
        </div>
      )}
      actions={repo?.busy && <span className="text-secondary" role="status">Syncing…</span>}
    >
    <div className="git-page">
      {state.repos.length === 0 && (
        <EmptyState icon={FolderGit2} title="No repositories yet"
          action={<button className="btn btn-primary" onClick={() => setAddOpen(true)}><Plus /> Add repository</button>}>
          Open one from this PC, clone one, or start a new one.
        </EmptyState>
      )}
      {repo && (
        <RepoView repo={repo} busy={busy} run={run} setDialog={setDialog}
          worktrees={worktrees} worktree={worktree}
          onWorktree={(w) => (w ? openWorktree(w) : setView({ parent: activeId, path: null, id: null }))} />
      )}
      {!repo && activeId && <Loading label="repository" />}

      {addOpen && (
        <AddRepoDialog onCancel={() => setAddOpen(false)} onAdd={addRepo} onInit={initRepo} onClone={cloneRepo} />
      )}

      {dialog}
    </div>
    </PageShell>
  )
}

const savedWidth = (key, fallback) => {
  const saved = Number(localStorage.getItem(key))
  return Number.isFinite(saved) && saved >= 200 ? saved : fallback
}

// One repository: its bar, then branches, commits (or a diff) and changes side by side as far as the width goes.
function RepoView({ repo, busy, run, setDialog, worktrees, worktree, onWorktree }) {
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
  const [treeWidth, setTreeWidth] = useState(() => savedWidth('gitTreeWidth', 280))
  const [changesWidth, setChangesWidth] = useState(() => savedWidth('gitChangesWidth', 340))
  const [columnsRef, room] = useWidth()
  // Three columns, two (changes under the branches), or one below the other.
  const columns = room >= 1100 ? 3 : room >= 680 ? 2 : 1
  const widest = Math.max(200, room * (columns === 3 ? 0.35 : 0.5))
  const branchMenu = useMenu('left')
  const stopResize = useRef(null)
  const filterTimer = useRef(null)
  const branchScrollRef = useRef(null)
  const commitListRef = useRef(null)
  const commitSentinelRef = useRef(null)
  const [pendingReveal, setPendingReveal] = useState(null)

  // Right column: the fixed commits tab plus closable diff tabs opened from the Changes panel.
  const [docTabs, setDocTabs] = useState([])
  const [activeDoc, setActiveDoc] = useState('commits')
  const [selectedCommitId, setSelectedCommitId] = useState(null)
  const [workingFiles, setWorkingFiles] = useState(null)
  const [workingError, setWorkingError] = useState('')
  const [commitFiles, setCommitFiles] = useState(null)
  const [commitError, setCommitError] = useState('')
  const selCommit = selectedCommitId ?? (repo.commits?.[0]?.id ?? null)

  useEffect(() => { setDocTabs([]); setActiveDoc('commits') }, [repo.id])
  useEffect(() => { setSelectedCommitId(null) }, [repo.id, repo.selectedBranch])

  const current = repo.isValid ? repo.current : null
  // The working-tree list is reloaded only when the current branch's changes actually change.
  const workingKey = JSON.stringify(current?.changes ?? null)
  useEffect(() => {
    if (!repo.isValid) { setWorkingFiles(null); return }
    let live = true
    gitApi.diffFiles(repo.id, 'working', null)
      .then((r) => { if (live) { setWorkingFiles(r.files || []); setWorkingError((r.failures ?? []).join(' ')) } })
      .catch((e) => { if (live) setWorkingError(e.message) })
    return () => { live = false }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [repo.id, repo.isValid, workingKey])

  useEffect(() => {
    setCommitFiles(null)
    setCommitError('')
    if (!repo.isValid || !selCommit) return
    let live = true
    gitApi.diffFiles(repo.id, 'commit', selCommit)
      .then((r) => { if (live) { setCommitFiles(r.files || []); setCommitError((r.failures ?? []).join(' ')) } })
      .catch((e) => { if (live) setCommitError(e.message) })
    return () => { live = false }
  }, [repo.id, repo.isValid, selCommit])

  // The diff of a file that was committed or put back shows nothing true any more.
  useEffect(() => {
    if (!workingFiles) return
    const gone = (t) => t.mode === 'working' && !workingFiles.some((f) => f.path === t.file.path)
    setDocTabs((tabs) => (tabs.some(gone) ? tabs.filter((t) => !gone(t)) : tabs))
  }, [workingFiles])
  useEffect(() => {
    if (activeDoc !== 'commits' && !docTabs.some((t) => t.key === activeDoc)) setActiveDoc('commits')
  }, [docTabs, activeDoc])

  // One tab shows whatever file was clicked last; `keep` gives the file a tab that stays.
  function openDiff(file, source, keep) {
    const mode = source === 'commit' ? 'commit' : 'working'
    const commit = source === 'commit' ? selCommit : null
    const key = `${mode}:${commit || ''}:${file.path}`
    setDocTabs((tabs) => {
      if (tabs.some((t) => t.key === key)) return keep ? tabs.map((t) => (t.key === key ? { ...t, kept: true } : t)) : tabs
      return [...tabs.filter((t) => t.kept), { key, file, mode, commit, kept: keep }]
    })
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

  // `side` is the column that changes: 'tree' on the left or 'changes' on the right.
  function startResize(e, side) {
    e.preventDefault()
    const left = side === 'tree'
    const setWidth = left ? setTreeWidth : setChangesWidth
    const startX = e.clientX
    const startWidth = Math.min(left ? treeWidth : changesWidth, widest)
    const maxWidth = widest

    // One width update per animation frame; the latest mouse position wins.
    let frame = 0
    let lastX = startX
    const widthFor = (x) => Math.min(Math.max(startWidth + (left ? x - startX : startX - x), 200), maxWidth)
    function onMove(ev) {
      lastX = ev.clientX
      if (!frame) frame = requestAnimationFrame(() => { frame = 0; setWidth(widthFor(lastX)) })
    }
    function onUp() {
      stopResize.current?.()
      setWidth((w) => { localStorage.setItem(left ? 'gitTreeWidth' : 'gitChangesWidth', String(w)); return w })
    }
    stopResize.current = () => {
      window.removeEventListener('mousemove', onMove)
      window.removeEventListener('mouseup', onUp)
      if (frame) {
        // Apply the last pending position before the width is saved.
        cancelAnimationFrame(frame)
        frame = 0
        setWidth(widthFor(lastX))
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
        <div className="git-conflicts">
          <h2>Conflicts <span className="muted">{repo.conflictedFiles.length}</span></h2>
          {repo.conflictedFiles.map((path) => (
            <div key={path} className="git-conflict">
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
            <span><b>{repo.operationLabel}</b> in progress. Checkout and other branch actions wait until it is finished.</span>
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
        </div>
      )}

      <RepoBar repo={repo} busy={busy} run={run} setDialog={setDialog} menu={branchMenu} current={current}
        worktrees={worktrees} worktree={worktree} onWorktree={onWorktree} />

      {!repo.isValid && (
        <EmptyState tone="error" title="This folder is not a git repository"
          action={<button className="btn btn-primary" onClick={() => setDialog(<FolderDialog repo={repo} run={run} onClose={() => setDialog(null)} />)}>Choose another folder</button>}>
          {repo.repositoryDir}
        </EmptyState>
      )}

      <div className={`git-columns cols-${columns}`} ref={columnsRef} hidden={!repo.isValid}
           style={{ '--tree-w': `${Math.min(treeWidth, widest)}px`, '--changes-w': `${Math.min(changesWidth, widest)}px` }}>
        {repo.isValid && (
          <>
            <div className="git-panel git-branches">
              <div className="git-panel-bar">
                <SearchField value={filter} onChange={onFilterChange} label="Branches" />
                <button className="btn btn-ghost btn-icon btn-sm" disabled={busy} title={allExpanded ? 'Collapse all' : 'Expand all'}
                        onClick={() => {
                          const next = !allExpanded
                          setAllExpanded(next)
                          run(() => gitApi.setAllExpanded(repo.id, next))
                        }}>{allExpanded ? <ChevronsDownUp /> : <ChevronsUpDown />}</button>
                <button className="btn btn-ghost btn-icon btn-sm" disabled={busy || !repo.checkedOutBranch} title="Find the current branch"
                        onClick={revealCurrentBranch}><LocateFixed /></button>
                <button className="btn btn-ghost btn-icon btn-sm" disabled={busy} title="New branch"
                        onClick={() => setDialog(<NewBranchDialog repo={repo} run={run} startPoint="" onClose={() => setDialog(null)} />)}><Plus /></button>
              </div>
              <div className="git-branch-scroll" ref={branchScrollRef}>
                {repo.pinned.length > 0 && (
                  <div className="pinned-block">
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
            </div>

            <div className="git-resizer at-tree" onMouseDown={(e) => startResize(e, 'tree')} title="Drag to resize" />

            <div className="git-panel git-main">
              <div className="git-panel-bar">
                <div className="doc-tabs">
                  <button className={`doc-tab${activeDoc === 'commits' ? ' active' : ''}`} onClick={() => setActiveDoc('commits')}
                          title={`Commits on ${repo.selectedBranch || '--'}`}>{repo.selectedBranch || 'Commits'}</button>
                  {docTabs.map((t) => (
                    <span key={t.key} className={`doc-tab${activeDoc === t.key ? ' active' : ''}${t.kept ? '' : ' preview'}`} title={t.file.path}
                          onMouseDown={(e) => { if (e.button === 1) { e.preventDefault(); closeDiff(t.key) } }}>
                      <button onClick={() => setActiveDoc(t.key)} onDoubleClick={() => openDiff(t.file, t.mode, true)}>{baseName(t.file.path)}</button>
                      <button className="doc-tab-close" title="Close" aria-label={`Close ${baseName(t.file.path)}`} onClick={() => closeDiff(t.key)}><X /></button>
                    </span>
                  ))}
                </div>
                {activeDoc === 'commits' && (
                  <>
                    <SearchField value={search} onChange={setSearch} label="Message, hash or author:name" />
                    <button className={`btn btn-ghost btn-icon btn-sm${searchAllRefs ? ' on' : ''}`} aria-pressed={searchAllRefs}
                            title={searchAllRefs ? 'Searching all branches' : 'Searching this branch only'} onClick={() => setSearchAllRefs(!searchAllRefs)}><Globe /></button>
                    <button className="btn btn-ghost btn-icon btn-sm" title={`Dates: ${dateMode}. Click to switch.`} onClick={toggleDateMode}><Clock /></button>
                  </>
                )}
              </div>

              {activeDoc === 'commits' ? (
                <div className="commit-list" ref={commitListRef}>
                  {allCommits.map((c, i) => (
                    <MemoCommitRow key={c.id} repo={repo} commit={c} busy={busy} run={stableRun} setDialog={setDialog} dateMode={dateMode}
                                   graph={graph?.[i]} graphWidth={graphWidth} index={i} allCommitsRef={allCommitsRef}
                                   selected={c.id === selCommit} onSelect={setSelectedCommitId} />
                  ))}
                  {allCommits.length === 0 && <p className="diff-empty">No commits.</p>}
                  {listHasMore && <div ref={commitSentinelRef} className="commit-sentinel" />}
                  {commitsLoading && <p className="text-secondary commit-loading">Loading more…</p>}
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

            <div className="git-resizer at-changes" onMouseDown={(e) => startResize(e, 'changes')} title="Drag to resize" />

            <div className="git-panel git-side">
              <Changes key={repo.id} repo={repo} branch={current} working={workingFiles} workingError={workingError}
                       commit={allCommits.find((c) => c.id === selCommit) ?? repo.commits?.find((c) => c.id === selCommit)}
                       commitFiles={commitFiles} commitError={commitError}
                       busy={busy} run={run} setDialog={setDialog} onOpen={openDiff} />
            </div>
          </>
        )}
      </div>
    </div>
  )
}

// The bar of a repository: the branch that is checked out, what is done with it all day, and the rest in a menu.
function RepoBar({ repo, busy, run, setDialog, menu, current, worktrees, worktree, onWorktree }) {
  const toast = useToast()
  const remote = remoteNames(repo)[0]
  const close = () => setDialog(null)
  const openReflog = async () => {
    try {
      const r = await gitApi.reflog(repo.id)
      setDialog(<ReflogDialog repo={repo} entries={r.entries || []} run={run} onClose={close} />)
    } catch (e) { toast(e.message, 'error') }
  }
  const off = !repo.isValid
  return (
    <div className="git-bar">
      {repo.isValid && (
        <>
          {current && (
            <button ref={menu.anchorRef} className="btn btn-secondary git-current" disabled={busy} onClick={menu.toggle} title="Everything for this branch">
              <span>{repo.isDetached ? 'Detached HEAD' : current.name}</span><ChevronDown />
            </button>
          )}
          {menu.at && current && (
            <BranchMenu repo={repo} branch={current} busy={busy} run={run} setDialog={setDialog} at={menu.at} onClose={menu.close} />
          )}
          {worktrees.length > 1 && (
            <select value={worktree ?? ''} disabled={busy} title="Worktree" aria-label="Worktree"
                    onChange={(e) => onWorktree(e.target.value ? worktrees.find((w) => w.path === e.target.value) : null)}>
              {worktrees.map((w, i) => <option key={w.path} value={i === 0 ? '' : w.path}>{w.branch || 'detached'}{i === 0 ? ' (main)' : ''}</option>)}
            </select>
          )}
          <button className="btn btn-ghost" disabled={busy} title={`Fetch ${remote}`} onClick={() => run(() => gitApi.fetch(repo.id, remote))}><RefreshCw /> Fetch</button>
          <button className="btn btn-ghost" disabled={busy || !current} title={`Pull from ${remote} and merge`} onClick={() => run(() => gitApi.pull(repo.id, remote))}>
            <ArrowDown /> Pull {current?.behindCount > 0 && <span className="count">{current.behindCount}</span>}
          </button>
          <button className="btn btn-ghost btn-icon" disabled={busy || !current} title={`Pull from ${remote} and rebase`} onClick={() => run(() => gitApi.pullRebase(repo.id, remote))}><ArrowDownUp /></button>
          <button className="btn btn-ghost" disabled={busy || !current || repo.isDetached} title={repo.isDetached ? 'Check out a branch to push' : `Push ${current?.name ?? ''} to ${remote}`} onClick={() => run(() => gitApi.push(repo.id, current.name, false, remote))}>
            <ArrowUp /> Push {current?.aheadCount > 0 && <span className="count">{current.aheadCount}</span>}
          </button>
        </>
      )}
      <span className="git-path mono" title={repo.repositoryDir}>{repo.repositoryDir}</span>
      <ItemMenu item={{ kind: 'repository', id: repo.id, title: repo.name }} title="Repository" kebabClassName="" extra={[
        { label: 'Open folder', disabled: busy || off, onClick: () => run(() => gitApi.openDirectory(repo.id)) },
        { label: 'Refresh', disabled: busy, onClick: () => run(() => gitApi.refresh(repo.id)) },
        { label: 'Remotes…', disabled: busy || off, onClick: () => setDialog(<RemotesDialog repo={repo} run={run} onClose={close} />) },
        { label: 'Worktrees…', disabled: busy || off, onClick: () => setDialog(<WorktreesDialog repo={repo} run={run} onClose={close} />) },
        { label: 'Submodules…', disabled: busy || off, onClick: () => setDialog(<SubmodulesDialog repo={repo} run={run} onClose={close} />) },
        { label: 'Reflog…', disabled: busy || off, onClick: openReflog },
        { label: 'Rename tab…', disabled: busy, onClick: () => setDialog(<PromptDialog title="Rename tab" label="Tab name" initial={repo.name}
          onSubmit={(v) => { close(); run(() => gitApi.renameRepo(repo.id, v)) }} onClose={close} />) },
        { label: 'Change folder…', disabled: busy, onClick: () => setDialog(<FolderDialog repo={repo} run={run} onClose={close} />) },
      ]} />
    </div>
  )
}
