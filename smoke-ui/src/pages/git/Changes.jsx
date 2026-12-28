import { useState } from 'react'
import { Archive, ExternalLink, RotateCcw, Upload } from 'lucide-react'
import { gitApi } from '../../api.js'
import '../../diff.css'
import { clickable } from '../../lib/clickable.js'
import ErrorText from '../../components/ErrorText.jsx'
import { PromptDialog } from './dialogs.jsx'
import { baseName, confirmThen, remoteNames } from './shared.js'

export const COMMIT_BOX_ID = 'git-commit-message'

// What was typed and which files were left out, per repository, so looking at another one does not lose it.
const drafts = new Map()
const EMPTY = { message: '', amend: false, amended: '', skipped: [] }

const COUNTS = (f) => (f.binary ? 'bin' : f.status === '?' ? 'new' : `+${f.additions} \u2212${f.deletions}`)

// One changed file. A click shows its diff, a double click keeps that diff open in a tab of its own.
function FileRow({ file, onOpen, children, action }) {
  const dir = file.path.slice(0, -baseName(file.path).length)
  return (
    <div className="changes-row">
      {children}
      <div className="changes-row-open" title={file.path} {...clickable(() => onOpen(file, false))} onDoubleClick={() => onOpen(file, true)}>
        <span className={`diff-status diff-status-${file.status}`}>{file.status}</span>
        <span className="changes-row-path">{baseName(file.path)}{dir && <span className="muted"> {dir}</span>}</span>
        <span className="changes-row-counts mono">{COUNTS(file)}</span>
      </div>
      {action}
    </div>
  )
}

function Files({ files, error, empty, children }) {
  if (!files && !error) return <div className="diff-empty">Loading…</div>
  if (!files?.length) return error ? <ErrorText message={error} /> : <div className="diff-empty">{empty}</div>
  return <><ErrorText message={error} /><div className="git-changes-list">{files.map(children)}</div></>
}

// Both kinds of changes at once: the working tree with the commit form, and below it the files of the selected commit.
export default function Changes({ repo, branch, working, workingError, commit, commitFiles, commitError, busy, run, setDialog, onOpen }) {
  const [draft, setDraftState] = useState(() => drafts.get(repo.id) ?? EMPTY)
  const setDraft = (patch) => {
    const next = { ...(drafts.get(repo.id) ?? EMPTY), ...patch }
    drafts.set(repo.id, next)
    setDraftState(next)
  }
  const { message, amend, skipped } = draft
  const chosen = (working ?? []).filter((f) => !skipped.includes(f.path))
  // A renamed file is two paths to git; without the old one its removal would stay behind.
  const picked = chosen.flatMap((f) => (f.status === 'R' && f.oldPath ? [f.path, f.oldPath] : [f.path]))
  const all = working?.length > 0 && chosen.length === working.length
  // A repository without a commit has no branch yet, and its first commit makes one.
  const unborn = !branch && !repo.commits?.length
  // Git takes a merge or a cherry-pick only as a whole.
  const whole = ['Merge', 'Cherry-pick'].includes(repo.operationLabel)
  const why = !branch && !unborn ? 'Check out a branch first'
    : repo.conflictedFiles?.length > 0 ? 'Resolve the conflicts first'
    : whole && !all ? `A ${repo.operationLabel.toLowerCase()} is committed with all its files`
    : chosen.length === 0 && !amend ? 'Choose at least one file'
    : message.trim() === '' ? 'Write a message first' : ''
  const ready = !busy && why === ''

  const toggle = (path) => setDraft({ skipped: skipped.includes(path) ? skipped.filter((p) => p !== path) : [...skipped, path] })

  // Amending starts from the message of the commit it changes, without replacing typed text. Turning it off takes that
  // message away again, unless it was edited.
  function setAmend(on) {
    if (!on) { setDraft(message === draft.amended ? { amend: false, amended: '', message: '' } : { amend: false, amended: '' }); return }
    setDraft({ amend: true })
    if (message.trim()) return
    gitApi.lastCommitMessage(repo.id, branch.name)
      .then((r) => {
        const now = drafts.get(repo.id)
        if (now?.amend && !now.message.trim()) setDraft({ message: r?.message || '', amended: r?.message || '' })
      })
      .catch(() => {})
  }

  // The text is dropped only once git has taken the commit.
  function commitFilesNow(push) {
    run(async () => {
      const r = await gitApi.commit(repo.id, message.trim(), amend, picked)
      if (r.failures?.length) return r
      // A file that was left out stays left out of the next commit too.
      setDraft({ ...EMPTY, skipped })
      return push ? gitApi.push(repo.id, branch.name, false, remoteNames(repo)[0]) : r
    }, push ? 'Committed and pushed.' : 'Committed.')
  }

  const discard = (f) => confirmThen(
    f.status === '?' ? `Delete untracked '${f.path}'? This cannot be undone.` : `Discard changes to '${f.path}'? This cannot be undone.`,
    'Discard', () => run(() => gitApi.discard(repo.id, [f.path])))

  const openWindow = (mode) => window.open(
    `/diff?repo=${encodeURIComponent(repo.id)}&mode=${mode}${mode === 'commit' ? `&commit=${encodeURIComponent(commit.id)}` : ''}`, '_blank', 'noopener')

  return (
    <div className="git-changes">
      <section className="git-changes-part">
        <header className="git-part-head">
          {working?.length > 0 && (
            <input type="checkbox" aria-label="All files" checked={all} ref={(el) => { if (el) el.indeterminate = !all && chosen.length > 0 }}
                   onChange={() => setDraft({ skipped: all ? working.map((f) => f.path) : [] })} />
          )}
          <h2>Changes{working?.length > 0 && <span className="muted"> {working.length}</span>}</h2>
          {working?.length > 0 && (
            <span className="git-part-actions">
              <button className="btn btn-ghost btn-icon btn-sm" disabled={busy} title="Stash all changes"
                      onClick={() => setDialog(<PromptDialog title="Stash changes" label="Message (optional)" allowEmpty
                        onSubmit={(v) => { setDialog(null); run(() => gitApi.stashSave(repo.id, v)) }} onClose={() => setDialog(null)} />)}><Archive /></button>
              <button className="btn btn-ghost btn-icon btn-sm" title="All changes in a new window" onClick={() => openWindow('working')}><ExternalLink /></button>
            </span>
          )}
        </header>
        <Files files={working} error={unborn ? '' : workingError} empty="Nothing to commit.">
          {(f) => (
            <FileRow key={f.path} file={f} onOpen={(file, keep) => onOpen(file, 'working', keep)}
              action={
                <button className="btn btn-ghost btn-sm btn-icon changes-row-discard" disabled={busy}
                        title={f.status === '?' ? 'Delete untracked file' : 'Discard changes'} onClick={() => discard(f)}><RotateCcw /></button>
              }>
              <input type="checkbox" aria-label={`Commit ${f.path}`} checked={!skipped.includes(f.path)} onChange={() => toggle(f.path)} />
            </FileRow>
          )}
        </Files>
        {(branch || unborn) && (
          <form className="git-commit" onSubmit={(e) => { e.preventDefault(); if (ready) commitFilesNow(false) }}>
            <textarea id={COMMIT_BOX_ID} rows={3} value={message} placeholder={repo.isDetached ? 'Message (detached HEAD)' : branch ? `Message for ${branch.name}` : 'Message'} aria-label="Commit message"
                      onChange={(e) => setDraft({ message: e.target.value })}
                      onKeyDown={(e) => { if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) { e.preventDefault(); if (ready) commitFilesNow(false) } }} />
            <div className="git-commit-row">
              <label className="git-check" title="Change the last commit instead of adding one">
                <input type="checkbox" checked={amend} disabled={!branch} onChange={(e) => setAmend(e.target.checked)} /> Amend
              </label>
              {/* An amended commit that was pushed before needs a force push, which stays a choice of its own. */}
              <button type="button" className="btn btn-secondary btn-sm btn-icon" aria-label="Commit and push" disabled={!ready || amend || !branch || repo.isDetached}
                      title={why || (amend ? 'Amend first, then push' : 'Commit and push')} onClick={() => commitFilesNow(true)}><Upload /></button>
              <button type="submit" className="btn btn-primary btn-sm" disabled={!ready} title={why || 'Ctrl+Enter'}>{amend ? 'Amend' : 'Commit'} {chosen.length || ''}</button>
            </div>
          </form>
        )}
      </section>

      {commit && (
        <section className="git-changes-part">
          <header className="git-part-head">
            <h2 title={commit.message}><span className="mono muted">{commit.shortId}</span> {commit.message}</h2>
            <span className="git-part-actions">
              <button className="btn btn-ghost btn-icon btn-sm" title="This commit in a new window" onClick={() => openWindow('commit')}><ExternalLink /></button>
            </span>
          </header>
          <Files files={commitFiles} error={commitError} empty="No files.">
            {(f) => <FileRow key={f.path} file={f} onOpen={(file, keep) => onOpen(file, 'commit', keep)} />}
          </Files>
        </section>
      )}
    </div>
  )
}
