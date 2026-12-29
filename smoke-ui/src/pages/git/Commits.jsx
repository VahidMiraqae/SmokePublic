import { memo } from 'react'
import { MoreVertical, Upload } from 'lucide-react'
import { gitApi } from '../../api.js'
import MenuPopup, { useMenu } from '../../components/MenuPopup.jsx'
import { CreateTagDialog, InteractiveRebaseDialog, NewBranchDialog } from './dialogs.jsx'
import { confirmThen, copyText, formatCommitDate, openCompare } from './shared.js'

// The rows of the commit list: the graph, the commit and its menu.

// Assigns each commit (newest first) a lane. `lanes` holds the commit id each lane is waiting for;
// a row records the lanes before it, its own column, and where its parents go.
export function computeGraph(commits) {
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

function CommitRow({ repo, commit, busy, run, setDialog, dateMode, graph, graphWidth, index, allCommitsRef, selected, onSelect }) {
  const menu = useMenu()
  const getAbove = () => allCommitsRef.current.slice(0, index)
  return (
    <div className={`commit-row${selected ? ' selected' : ''}`} onClick={() => onSelect(commit.id)}
         onContextMenu={busy ? undefined : menu.openAt}>
      {graph && <GraphCell g={graph} width={graphWidth} />}
      <span className="mono text-secondary commit-hash">{commit.shortId}</span>
      {commit.isLocal && <Upload className="icon-warn" title="Not pushed to origin yet" />}
      <span className="commit-message" title={commit.message}>{commit.message}</span>
      <span className="text-secondary commit-author">{commit.authorName}</span>
      <span className="text-secondary commit-date">{formatCommitDate(commit.date, dateMode)}</span>
      <button ref={menu.anchorRef} className="btn btn-ghost btn-icon btn-sm commit-more" disabled={busy} title="More"
              onClick={menu.toggle}><MoreVertical /></button>
      {menu.at && (
        <CommitMenu repo={repo} commit={commit} getAbove={getAbove} busy={busy} run={run} setDialog={setDialog} at={menu.at} onClose={menu.close} />
      )}
    </div>
  )
}

export const MemoCommitRow = memo(CommitRow)

function CommitMenu({ repo, commit, getAbove, busy, run, setDialog, at, onClose }) {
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
    <MenuPopup at={at} onClose={onClose}>
      {items.map(([label, fn], i) => (
        <button key={i} className="menu-item" disabled={busy} onClick={() => { fn(); onClose() }}>{label}</button>
      ))}
    </MenuPopup>
  )
}
