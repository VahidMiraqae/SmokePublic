import { useState } from 'react'
import { useUpdate, getUpdate, getReleaseNotes, installUpdate as requestInstall, watchForRestart } from './useUpdate.js'

// Settings block for updates (SmokePublic only; see useUpdate.js).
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

  return (
    <section className="settings-section">
      <h2>Updates</h2>
      <div className="flex gap-8 items-center">
        <span>
          {update?.available
            ? `Smoke ${update.latest} is available (you have ${update.current}).`
            : update?.failed ? 'Could not read update status.'
            : update ? `Smoke ${update.current} is up to date.` : 'Checking for updates…'}
        </span>
        {update?.available ? (
          <>
            <button className="btn btn-primary btn-sm" onClick={installUpdate} disabled={installingUpdate || restarting}>
              {installingUpdate ? 'Installing…' : restarting ? 'Restarting…' : `Update to ${update.latest}`}
            </button>
            {/* The wait ends in a reload; if it does not, the user still needs a way out. */}
            {restarting && <button className="btn btn-secondary btn-sm" onClick={() => location.reload()}>Reload now</button>}
          </>
        ) : (
          <button className="btn btn-secondary btn-sm" onClick={checkForUpdate} disabled={checkingUpdate}>
            {checkingUpdate ? 'Checking…' : 'Check for updates'}
          </button>
        )}
      </div>
      {updateNote && <div className="hint">{updateNote}</div>}

      <div className="flex gap-8 items-center">
        <button className="btn btn-secondary btn-sm" onClick={toggleNotes}>
          {notesOpen ? 'Hide release notes' : 'Release notes'}
        </button>
        {notesOpen && notesBusy && <span className="hint">Loading…</span>}
      </div>
      {notesOpen && notesError && <div className="hint">{notesError}</div>}
      {notesOpen && notes?.length === 0 && <div className="hint">No published releases.</div>}
      {notesOpen && notes?.map((n) => (
        <div key={n.version} className="release-note">
          <div className="release-note-head">
            <b>{n.version}</b>
            {n.publishedAt && <span className="hint">{n.publishedAt.slice(0, 10)}</span>}
            {n.url && <a className="hint" href={n.url} target="_blank" rel="noreferrer">release page</a>}
          </div>
          {n.body
            ? <div className="release-note-body">{n.body}</div>
            : <div className="hint">No notes were written for this release.</div>}
        </div>
      ))}
    </section>
  )
}
