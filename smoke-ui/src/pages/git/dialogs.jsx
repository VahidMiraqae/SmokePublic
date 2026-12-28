import { useEffect, useState } from 'react'
import { gitApi, jiraApi } from '../../api.js'
import Dialog from '../../components/Dialog.jsx'
import DirectoryPicker from '../../components/DirectoryPicker.jsx'
import Field from '../../components/Field.jsx'
import { usePrompt } from '../../components/PromptDialog.jsx'
import { jiraBranchName } from '../../lib/jiraBranch.js'
import { confirmThen } from './shared.js'

export function RemotesDialog({ repo, run, onClose }) {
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
export function InteractiveRebaseDialog({ repo, base, commits, run, onClose }) {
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
export function WorktreesDialog({ repo, run, onClose }) {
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

export function SubmodulesDialog({ repo, run, onClose }) {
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

export function AddRepoDialog({ onCancel, onAdd, onInit, onClone }) {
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

// The Jira tickets on the Jira page are offered as names, so a branch for one needs no trip there.
export function NewBranchDialog({ repo, run, startPoint, onClose }) {
  const [name, setName] = useState('')
  const [tickets, setTickets] = useState([])
  useEffect(() => {
    let live = true
    jiraApi.getState().then((s) => { if (live && s?.loggedIn) setTickets(s.tasks ?? []) }).catch(() => {})
    return () => { live = false }
  }, [])
  return (
    <Dialog title="New branch" onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
              <button className="btn btn-primary" disabled={!name.trim()} onClick={() => { onClose(); run(() => gitApi.createBranch(repo.id, name.trim(), startPoint || null)) }}>Create</button>
            </>}>
      <Field label={<>Branch name {startPoint ? `(from '${startPoint}')` : '(from current HEAD)'}</>}>
        <input value={name} onChange={(e) => setName(e.target.value)} list="branch-tickets" autoComplete="off" autoFocus />
      </Field>
      <datalist id="branch-tickets">{tickets.map((t) => <option key={t.id} value={jiraBranchName(t)}>{t.summary}</option>)}</datalist>
    </Dialog>
  )
}

export function PromptDialog({ title, label, initial = '', allowEmpty = false, onSubmit, onClose }) {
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

export function PathPickerDialog({ title, verb, paths, onSubmit, onClose }) {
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

export function CreateTagDialog({ repo, commit, run, onClose }) {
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

export function ReflogDialog({ repo, entries, run, onClose }) {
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

export function CreateMergeRequestDialog({ repo, branch, run, onClose }) {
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

export function DeleteFolderDialog({ repo, folder, branches, run, onClose }) {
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

export function SquashMergeDialog({ repo, branch, run, onClose }) {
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

export function DeleteBranchDialog({ repo, branch, run, onClose }) {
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

export function ExportDialog({ repo, run, onClose }) {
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

export async function cleanFlow(repo, run, setDialog, onClose) {
  const r = await gitApi.cleanDryRun(repo.id)
  onClose()
  if (!r.paths?.length) {
    run(() => Promise.resolve({ failures: ['Nothing to clean -- no untracked files or directories.'] }))
    return
  }
  setDialog(<PathPickerDialog title="Clean untracked" verb="Clean" paths={r.paths}
    onSubmit={(paths) => { setDialog(null); run(() => gitApi.clean(repo.id, paths)) }} onClose={() => setDialog(null)} />)
}

// Points the tab at another folder, for a repository that was moved.
export function FolderDialog({ repo, run, onClose }) {
  const [dir, setDir] = useState(repo.repositoryDir || '')
  return (
    <Dialog title="Repository folder" onClose={onClose}
            footer={<>
              <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
              <button className="btn btn-primary" disabled={!dir.trim() || dir.trim() === repo.repositoryDir}
                      onClick={() => { onClose(); run(() => gitApi.setDirectory(repo.id, dir.trim())) }}>Save</button>
            </>}>
      <DirectoryPicker value={dir} onChange={setDir} />
    </Dialog>
  )
}
