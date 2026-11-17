import { useCallback, useEffect, useRef, useState } from 'react'
import {
  RefreshCw, Plus, X, Folder, FolderOpen, GitBranch, Tag, Archive, Cloud,
  Pin, Check, ChevronRight, ChevronDown, Play, Trash2, Copy, Upload, Download,
  GitMerge, FileDiff, RotateCcw, Square, Save, Package, Pencil,
  ChevronsDownUp, ChevronsUpDown, Clock,
} from 'lucide-react'
import { gitApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import Dialog from '../components/Dialog.jsx'
import DirectoryPicker from '../components/DirectoryPicker.jsx'
import Loading from '../components/Loading.jsx'

// Last repo tab the user viewed, restored across navigation and restarts.
const ACTIVE_REPO_KEY = 'ashort-git-active-repo'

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
  const [busy, setBusy] = useState(false)
  const [addOpen, setAddOpen] = useState(false)
  const [dialog, setDialog] = useState(null)
  const toast = useToast()

  // Read the current selection synchronously from inside callbacks, so a
  // response can be routed without waiting for a re-render.
  const activeIdRef = useRef(activeId)
  useEffect(() => { activeIdRef.current = activeId }, [activeId])

  // Tabs come from /state and carry only { id, name }. The active repo's full
  // detail (tree, branches, commits) is a separate request, so opening Git no
  // longer builds every repo's tree and runs git log for each of them.
  const reloadActive = useCallback(async () => {
    const id = activeIdRef.current
    if (!id) return
    try {
      setActiveRepo(await gitApi.getRepo(id))
    } catch {
      // keep the previous detail rather than blanking the page
    }
  }, [])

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
      if (r.state.id === activeIdRef.current) setActiveRepo(r.state)
    }
  }, [applyTabs, reloadActive])

  const refresh = useCallback(async () => {
    try {
      applyTabs(await gitApi.getState())
    } catch (e) {
      toast(e.message, 'error')
      setState({ repos: [] })
      setLoading(false)
    }
  }, [applyTabs, toast])

  useEffect(() => { refresh() }, [refresh])

  // Load the selected repo's detail whenever the tab changes.
  useEffect(() => {
    if (!activeId) { setActiveRepo(null); setLoading(false); return }
    let live = true
    gitApi.getRepo(activeId)
      .then((dto) => { if (live) setActiveRepo(dto) })
      .catch(() => {})
      .finally(() => { if (live) setLoading(false) })
    return () => { live = false }
  }, [activeId])

  // Remember the selected repo tab so returning to Git reopens the same one.
  useEffect(() => {
    try {
      if (activeId) localStorage.setItem(ACTIVE_REPO_KEY, activeId)
      else localStorage.removeItem(ACTIVE_REPO_KEY)
    } catch {
      // storage may be unavailable; selection still works for this session
    }
  }, [activeId])

  // Full detail for the selected tab only; loaded by the activeId effect.
  const repo = activeRepo && activeRepo.id === activeId ? activeRepo : null

  // Refresh the active repo when the window regains focus, the tab becomes
  // visible again, or every few seconds while idle. The DOM focus event alone
  // is not reliable in a hosted WebView, so visibility + polling back it up.
  const busyRef = useRef(busy)
  useEffect(() => { busyRef.current = busy }, [busy])

  useEffect(() => {
    function refreshActive() {
      if (!activeId || busyRef.current) return
      if (document.visibilityState === 'hidden') return
      gitApi.refresh(activeId).then(applyResponse).catch(() => {})
    }
    function onVisibility() { if (document.visibilityState === 'visible') refreshActive() }
    window.addEventListener('focus', refreshActive)
    document.addEventListener('visibilitychange', onVisibility)
    const timer = setInterval(refreshActive, 5000)
    return () => {
      window.removeEventListener('focus', refreshActive)
      document.removeEventListener('visibilitychange', onVisibility)
      clearInterval(timer)
    }
  }, [activeId, applyResponse])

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

  async function closeRepo(id) {
    await run(() => gitApi.closeRepo(id))
  }

  if (loading) return <Loading label="Git" />
  if (!state) return <Loading label="Git" />

  return (
    <div className="git-page">
      <div className="page-header">
        <div>
          <h1>Git</h1>
          <div className="subtitle">Browse and manage your repositories.</div>
        </div>
        <div className="flex gap-8 items-center">
          {repo && (
            <button className="btn btn-secondary btn-icon" disabled={busy}
                    onClick={() => run(() => gitApi.refresh(repo.id))} title="Refresh"><RefreshCw /></button>
          )}
          <button className="btn btn-primary" onClick={() => setAddOpen(true)}><Plus /> Add Repository</button>
        </div>
      </div>

      {state.repos.length === 0 && (
        <div className="section">
          <p className="text-secondary">No repositories yet. Add one to get started.</p>
        </div>
      )}


      {state.repos.length > 0 && (
        <>
          <div className="tabs">
            {state.repos.map((r) => (
              <button key={r.id} className={`tab${r.id === activeId ? ' active' : ''}`}
                      onClick={() => { activeIdRef.current = r.id; setActiveRepo(null); setActiveId(r.id) }}>
                {r.name || 'Untitled'}
                <span className="tab-close" title="Close"
                      onClick={(e) => { e.stopPropagation(); closeRepo(r.id) }}><X /></span>
              </button>
            ))}
          </div>

          {repo && (
            <RepoView repo={repo} busy={busy} run={run} setDialog={setDialog} />
          )}
          {!repo && activeId && <Loading label="repository" />}
        </>
      )}


      {addOpen && (
        <AddRepoDialog onCancel={() => setAddOpen(false)} onAdd={addRepo} />
      )}

      {dialog}
    </div>
  )
}

function RepoView({ repo, busy, run, setDialog }) {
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
  const filterTimer = useRef(null)
  const branchScrollRef = useRef(null)
  const commitListRef = useRef(null)
  const commitSentinelRef = useRef(null)
  const [pendingReveal, setPendingReveal] = useState(null)

  // Infinite scroll over the commits list. The repo DTO already carries the
  // first page (repo.commits); these track the extra pages we append.
  const COMMIT_PAGE_SIZE = 50
  const [extraCommits, setExtraCommits] = useState([])
  const [commitsHasMore, setCommitsHasMore] = useState(true)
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

  const loadMoreCommits = useCallback(async () => {
    if (commitsLoadingRef.current || !commitsHasMore) return
    const branch = commitsBranchRef.current
    if (!branch || branch !== repo.selectedBranch) return
    commitsLoadingRef.current = true
    setCommitsLoading(true)
    try {
      const skip = (repo.commits?.length ?? 0) + extraCommits.length
      const r = await gitApi.getCommitPage(repo.id, skip, COMMIT_PAGE_SIZE)
      // Drop the page if the user switched branches while it was in flight.
      if (commitsBranchRef.current !== repo.selectedBranch) return
      setExtraCommits((prev) => prev.concat(r.commits || []))
      setCommitsHasMore(Boolean(r.hasMore))
    } catch {
      // keep what we have; the user can scroll again to retry
    } finally {
      commitsLoadingRef.current = false
      setCommitsLoading(false)
    }
  }, [repo.id, repo.selectedBranch, repo.commits, extraCommits, commitsHasMore, COMMIT_PAGE_SIZE])

  // Load the next page when the sentinel under the list scrolls into view.
  useEffect(() => {
    const root = commitListRef.current
    const target = commitSentinelRef.current
    if (!root || !target || !commitsHasMore) return
    const observer = new IntersectionObserver((entries) => {
      if (entries.some((e) => e.isIntersecting)) loadMoreCommits()
    }, { root, rootMargin: '200px' })
    observer.observe(target)
    return () => observer.disconnect()
  }, [loadMoreCommits, commitsHasMore, repo.id])

  const allCommits = extraCommits.length ? [...(repo.commits || []), ...extraCommits] : (repo.commits || [])

  function startResize(e) {
    e.preventDefault()
    const startX = e.clientX
    const startWidth = treeWidth
    const maxWidth = Math.max((columnsRef.current?.offsetWidth ?? 1200) - 260, 260)

    function onMove(ev) {
      setTreeWidth(Math.min(Math.max(startWidth + ev.clientX - startX, 200), maxWidth))
    }
    function onUp() {
      window.removeEventListener('mousemove', onMove)
      window.removeEventListener('mouseup', onUp)
      setTreeWidth((w) => { localStorage.setItem('gitTreeWidth', String(w)); return w })
    }
    window.addEventListener('mousemove', onMove)
    window.addEventListener('mouseup', onUp)
  }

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
      <div className="current-branch-banner">
        <GitBranch />
        {repo.isDetached ? <span>Detached HEAD</span> : <>
          <span>On branch</span>
          <b className="current-branch-name">{repo.checkedOutBranch || repo.selectedBranch || '--'}</b>
        </>}
      </div>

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
        <div className="field">
          <label>Repository</label>
          <input key={repo.id} defaultValue={repo.repositoryDir} disabled={busy}
                 onBlur={(e) => { if (e.target.value !== repo.repositoryDir) run(() => gitApi.setDirectory(repo.id, e.target.value)) }}
                 onKeyDown={(e) => { if (e.key === 'Enter') e.target.blur() }} />
        </div>
        <div className="flex gap-8">
          <button className="btn btn-secondary btn-sm" disabled={busy}
                  onClick={() => setDialog(<PromptDialog title="Rename tab" label="Tab name" initial={repo.name}
                    onSubmit={(v) => { setDialog(null); run(() => gitApi.renameRepo(repo.id, v)) }} onClose={() => setDialog(null)} />)}>Rename tab</button>
          <button className="btn btn-secondary btn-sm" disabled={busy || !repo.isValid}
                  onClick={() => run(() => gitApi.openDirectory(repo.id))}>Open folder</button>
          <button className="btn btn-secondary btn-sm" disabled={busy || !repo.isValid}
                  onClick={async () => {
                    try {
                      const r = await gitApi.reflog(repo.id)
                      setDialog(<ReflogDialog repo={repo} entries={r.entries || []} run={run} onClose={() => setDialog(null)} />)
                    } catch (e) { toast(e.message, 'error') }
                  }}>Reflog</button>
        </div>
        {!repo.isValid && <p className="text-error">This path is not a git repository.</p>}
      </div>

      {repo.isValid && (
        <div className="git-columns" ref={columnsRef}
             style={{ gridTemplateColumns: `${treeWidth}px 8px 1fr` }}>
          <div className="section">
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
          </div>

          <div className="git-resizer" onMouseDown={startResize} title="Drag to resize" />

          <div className="section">
            <div className="section-title">
              <span>Commits on {repo.selectedBranch || '--'}</span>
              <button className="btn btn-ghost btn-icon btn-sm" title={`Dates: ${dateMode} — click to switch`}
                      onClick={toggleDateMode}><Clock /></button>
            </div>
            <div className="commit-list" ref={commitListRef}>
              {allCommits.map((c) => (
                <CommitRow key={c.id} repo={repo} commit={c} busy={busy} run={run} setDialog={setDialog} toast={toast} dateMode={dateMode} />
              ))}
              {allCommits.length === 0 && <p className="text-secondary">No commits.</p>}
              {commitsHasMore && <div ref={commitSentinelRef} className="commit-sentinel" />}
              {commitsLoading && <p className="text-secondary commit-loading">Loading more…</p>}
            </div>
          </div>
        </div>
      )}
    </div>
  )
}


// Mirrors GitChangeType (Svm.Common). Accepts the name ("Modified"), the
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
    items.push(['Fetch', () => run(() => gitApi.fetch(repo.id))])
    items.push(['Pull (Merge)', () => run(() => gitApi.pull(repo.id))])
    items.push(['Pull (Rebase)', () => run(() => gitApi.pullRebase(repo.id))])
    items.push(['Push', () => run(() => gitApi.push(repo.id, branch.name))])
    if (branch.hasChanges) {
      items.push(['Commit…', () => setDialog(<CommitDialog repo={repo} branch={branch} run={run} onClose={() => { setDialog(null); onClose() }} />)])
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
    items.push(['Merge into current', () => confirmThen(`Merge '${branch.name}' into the current branch?`, 'Merge', () => run(() => gitApi.merge(repo.id, branch.name)))])
    items.push(['Squash merge into current…', () => setDialog(<SquashMergeDialog repo={repo} branch={branch} run={run} onClose={() => { setDialog(null); onClose() }} />)])
    items.push(['Rebase current onto this', () => confirmThen(`Fetch and rebase the current branch onto '${branch.name}'?`, 'Rebase', () => run(() => gitApi.rebase(repo.id, branch.name)))])
    items.push(['Push', () => run(() => gitApi.push(repo.id, branch.name))])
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

function CommitRow({ repo, commit, busy, run, setDialog, toast, dateMode }) {
  const [open, setOpen] = useState(false)
  const anchorRef = useRef(null)
  const menuPos = useMenuPosition(anchorRef, open, 200)
  return (
    <div className="commit-row">
      <span className="mono text-secondary commit-hash">{commit.shortId}</span>
      {commit.isLocal && <Upload className="icon-warn" title="Not pushed to origin yet" />}
      <span className="commit-message" title={commit.message}>{commit.message}</span>
      <span className="text-secondary commit-author">{commit.authorName}</span>
      <span className="text-secondary commit-date">{formatCommitDate(commit.date, dateMode)}</span>
      <button ref={anchorRef} className="btn btn-ghost btn-icon btn-sm" disabled={busy} title="More"
              onClick={() => setOpen((o) => !o)}>⋯</button>
      {open && (
        <CommitMenu repo={repo} commit={commit} busy={busy} run={run} setDialog={setDialog} toast={toast} pos={menuPos} onClose={() => setOpen(false)} />
      )}
    </div>
  )
}

function CommitMenu({ repo, commit, busy, run, setDialog, toast, pos, onClose }) {
  const canMutate = !repo.isInOperation
  const items = []
  if (canMutate) {
    items.push(['Checkout', () => run(() => gitApi.checkout(repo.id, commit.id), 'Checked out (detached HEAD).')])
    items.push(['Cherry-pick', () => confirmThen(`Cherry-pick commit ${commit.shortId}?`, 'Cherry-pick', () => run(() => gitApi.cherryPick(repo.id, commit.id)))])
    items.push(['Revert', () => confirmThen(`Revert commit ${commit.shortId}?`, 'Revert', () => run(() => gitApi.revert(repo.id, commit.id)))])
  }
  items.push(['Create tag…', () => setDialog(<CreateTagDialog repo={repo} commit={commit} run={run} onClose={() => { setDialog(null); onClose() }} />)])
  items.push(['Open diff viewer', () => window.open(`/diff?repo=${encodeURIComponent(repo.id)}&mode=commit&commit=${encodeURIComponent(commit.id)}`, '_blank', 'noopener')])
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

function AddRepoDialog({ onCancel, onAdd }) {
  const [dir, setDir] = useState('')
  return (
    <Dialog title="Add Repository" onClose={onCancel}
            footer={<>
              <button className="btn btn-secondary" onClick={onCancel}>Cancel</button>
              <button className="btn btn-primary" disabled={!dir.trim()} onClick={() => onAdd(dir.trim())}>Add</button>
            </>}>
      <div className="field">
        <label>Repository folder</label>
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
      <div className="field">
        <label>Branch name {startPoint ? `(from '${startPoint}')` : '(from current HEAD)'}</label>
        <input value={name} onChange={(e) => setName(e.target.value)} autoFocus />
      </div>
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
      <div className="field">
        <label>{label}</label>
        <input value={value} onChange={(e) => setValue(e.target.value)} autoFocus
               onKeyDown={(e) => { if (e.key === 'Enter') onSubmit(value.trim()) }} />
      </div>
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
      <div className="field">
        <label>Message</label>
        <textarea value={message} onChange={(e) => setMessage(e.target.value)} autoFocus />
      </div>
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
      <div className="field">
        <label>Tag name</label>
        <input value={name} onChange={(e) => setName(e.target.value)} autoFocus />
      </div>
      <div className="field">
        <label>Message (optional, blank for a lightweight tag)</label>
        <input value={message} onChange={(e) => setMessage(e.target.value)} />
      </div>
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
      <div className="field">
        <label>Target branch</label>
        <input value={target} onChange={(e) => setTarget(e.target.value)} autoFocus />
      </div>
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
      <div className="field">
        <label>Commit message</label>
        <textarea value={message} onChange={(e) => setMessage(e.target.value)} autoFocus />
      </div>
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

function confirmThen(message, title, action) {
  // Native confirm matches the desktop app's Yes/No MessageBox semantics.
  if (window.confirm(message)) action()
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
