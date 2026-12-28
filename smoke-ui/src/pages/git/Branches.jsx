import { useEffect, useRef, useState } from 'react'
import {
  Archive, Check, ChevronDown, ChevronRight, Cloud, Download, Folder, FolderOpen, GitBranch, MoreVertical, Pin, Play,
  Tag, Trash2, Upload,
} from 'lucide-react'
import { gitApi } from '../../api.js'
import MenuPopup, { useMenu } from '../../components/MenuPopup.jsx'
import { COMMIT_BOX_ID } from './Changes.jsx'
import {
  CreateMergeRequestDialog, DeleteBranchDialog, DeleteFolderDialog, ExportDialog, NewBranchDialog, PathPickerDialog,
  PromptDialog, SquashMergeDialog, cleanFlow,
} from './dialogs.jsx'
import { collectBranchNames, confirmThen, copyText, openCompare, remoteNames, remoteSuffix } from './shared.js'

// The branch tree: folders, branches, stashes, tags and remote branches, with the menu of a branch.

function containerIcon(node) {
  if (!node) return null
  if (node.name === 'Stashes') return <Archive />
  if (node.name === 'Tags') return <Tag />
  if (node.name === 'Remote') return <Cloud />
  return null
}

export function TreeNode({ node, repo, busy, run, setDialog, toggleFolder }) {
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
            <div className="row-actions" onClick={(e) => e.stopPropagation()}>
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
        <div className="row-actions">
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
        <div className="row-actions">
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
        <div className="row-actions">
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

export function BranchRow({ repo, branch, busy, run, setDialog, onCheckout }) {
  const menu = useMenu()
  const isSelected = repo.selectedBranch === branch.name
  return (
    <div className={`tree-row leaf selectable${branch.isCheckedout ? ' checkedout' : ''}${isSelected ? ' selected' : ''}`}
         data-branch={branch.name}
         onContextMenu={busy ? undefined : menu.openAt}
         onClick={() => { if (!isSelected) run(() => gitApi.selectBranch(repo.id, branch.name)) }}
         onDoubleClick={() => { if (!branch.isCheckedout) onCheckout() }}
         title={branch.isCheckedout ? 'Current branch' : 'Double-click to check out'}>
      <GitBranch className={branch.isCheckedout ? 'branch-current-icon' : ''} />
      <span className="tree-label" style={{ fontWeight: branch.isCheckedout ? 600 : 400 }}>{branch.name}</span>
      {branch.hasRemote && <Cloud className="icon-muted" />}
      {(branch.aheadCount > 0 || branch.behindCount > 0) && (
        <span className="icon-muted" title={`${branch.aheadCount} ahead, ${branch.behindCount} behind upstream`}>
          {branch.aheadCount > 0 && `↑${branch.aheadCount}`}{branch.aheadCount > 0 && branch.behindCount > 0 && ' '}{branch.behindCount > 0 && `↓${branch.behindCount}`}
        </span>
      )}
      {branch.hasChanges && <ChangesBadge branch={branch} />}
      <div className="row-actions" onDoubleClick={(e) => e.stopPropagation()}>
        <button className="btn btn-ghost btn-icon btn-sm" disabled={busy} title={branch.isPinned ? 'Unpin' : 'Pin'}
                onClick={(e) => { e.stopPropagation(); run(() => gitApi.pinBranch(repo.id, branch.name, !branch.isPinned)) }}><Pin /></button>
        <button ref={menu.anchorRef} className="btn btn-ghost btn-icon btn-sm" disabled={busy} title="More"
                onClick={menu.toggle}><MoreVertical /></button>
      </div>

      {menu.at && <BranchMenu repo={repo} branch={branch} busy={busy} run={run} setDialog={setDialog} at={menu.at} onClose={menu.close} />}
    </div>
  )
}

// Offered only when the remote has commits the branch lacks, i.e. a plain push would be rejected.
function forcePushItem(branch, repo, run) {
  return ['Force push (with lease)…', () => confirmThen(
    `Overwrite '${branch.name}' on the remote with your local branch? It has ${branch.behindCount} commit(s) you don't have; they will be lost on the remote. The push is refused if someone else pushed in the meantime.`,
    'Force Push', () => run(() => gitApi.push(repo.id, branch.name, true)))]
}

export function BranchMenu({ repo, branch, busy, run, setDialog, at, onClose }) {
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
      if (!repo.isDetached) items.push([`Push${at}`, () => run(() => gitApi.push(repo.id, branch.name, false, remote))])
    }
    if (branch.behindCount > 0) items.push(forcePushItem(branch, repo, run))
    if (branch.hasChanges) {
      // The message box is in the Changes panel; it takes the focus once the menu is gone.
      items.push(['Commit…', () => setTimeout(() => document.getElementById(COMMIT_BOX_ID)?.focus(), 0)])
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
    <MenuPopup at={at} onClose={onClose}>
      {items.map(([label, fn], i) => (
        <button key={i} className={`menu-item${label.startsWith('Delete') || label.startsWith('Discard') ? ' danger' : ''}`}
                disabled={busy} onClick={() => { fn(); onClose() }}>{label}</button>
      ))}
    </MenuPopup>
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
// the rendered popup, so it is correct for a short table.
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
