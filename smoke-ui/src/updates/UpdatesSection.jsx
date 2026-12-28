import { useState } from 'react'
import { useUpdate, getUpdate, getReleaseNotes, installUpdate as requestInstall, watchForRestart } from './useUpdate.js'
import { updatesEnabled } from './feature.js'
import Panel from '../components/Panel.jsx'
import ErrorText from '../components/ErrorText.jsx'

// Settings block for updates. A build that is updated by hand renders nothing at all (feature.js).
export default function UpdatesSection() {
  const { update, setUpdate } = useUpdate()
  const [checkingUpdate, setCheckingUpdate] = useState(false)
  const [installingUpdate, setInstallingUpdate] = useState(false)
  // Set while the restarted app is being waited for, and cleared when that wait gives up.
  const [restarting, setRestarting] = useState(false)
  const [updateNote, setUpdateNote] = useState('')
  const [notesOpen, setNotesOpen] = useState(false)
  const [notes, setNotes] = useState(null) // null until they have been read once
  const [notesBusy, setNotesBusy] = useState(false)
  const [notesError, setNotesError] = useState('')

  // The notes come from GitHub, so they are read only when the list is first opened, not on every Settings visit.
  async function toggleNotes() {
    const open = !notesOpen
    setNotesOpen(open)
    if (!open || notes !== null || notesBusy) return
    setNotesBusy(true)
    setNotesError('')
    try {
      setNotes((await getReleaseNotes()).notes)
    } catch (e) {
      setNotesError(e.message)
    } finally {
      setNotesBusy(false)
    }
  }

  async function checkForUpdate() {
    setCheckingUpdate(true)
    setUpdateNote('')
    try {
      setUpdate(await getUpdate(true))
    } catch (e) {
      setUpdateNote(e.message)
    } finally {
      setCheckingUpdate(false)
    }
  }

  async function installUpdate() {
    if (installingUpdate) return
    setInstallingUpdate(true)
    setUpdateNote('')
    try {
      const r = await requestInstall()
      setRestarting(true)
      setUpdateNote(`Smoke ${r.version} is installed and Smoke is restarting. This page reloads on its own when it is back.`)
      watchForRestart(r.version, (message) => { setRestarting(false); setUpdateNote(message) })
    } catch (e) {
      setUpdateNote(e.message)
      setInstallingUpdate(false)
    }
  }

  if (!updatesEnabled) return null

  const state = update?.available ? `Smoke ${update.latest} is available`
    : update?.failed ? 'Could not read the update status'
      : update ? 'Up to date' : 'Checking…'

  return (
    <Panel title="Updates" actions={update?.available ? (
      <>
        {/* The wait ends in a reload; if it does not, the user still needs a way out. */}
        {restarting && <button className="btn btn-secondary btn-sm" onClick={() => location.reload()}>Reload now</button>}
        <button className="btn btn-secondary btn-sm" onClick={installUpdate} disabled={installingUpdate || restarting}>
          {restarting ? 'Restarting…' : installingUpdate ? 'Installing…' : 'Install'}
        </button>
      </>
    ) : (
      <button className="btn btn-secondary btn-sm" onClick={checkForUpdate} disabled={checkingUpdate}>{checkingUpdate ? 'Checking…' : 'Check'}</button>
    )}>
      <div>{state}{update?.current && <span className="text-secondary"> · you have {update.current}</span>}</div>
      {updateNote && <div role="status">{updateNote}</div>}
      <button className="btn btn-ghost btn-sm release-toggle" aria-expanded={notesOpen} onClick={toggleNotes}>{notesOpen ? 'Hide release notes' : 'Release notes'}</button>
      {notesOpen && (
        <>
          {notesBusy && <div className="text-secondary">Loading…</div>}
          <ErrorText message={notesError} />
          {notes?.length === 0 && <div className="text-secondary">No published releases.</div>}
          {notes?.map((n) => (
            <div key={n.version} className="release-note">
              <div className="release-note-head">
                <strong>{n.url ? <a href={n.url} target="_blank" rel="noreferrer" title="Open the release page">{n.version}</a> : n.version}</strong>
                {n.publishedAt && <span className="hint">{n.publishedAt.slice(0, 10)}</span>}
              </div>
              <div className={n.body ? 'release-note-body' : 'text-secondary'}>{n.body || 'No notes.'}</div>
            </div>
          ))}
        </>
      )}
    </Panel>
  )
}
