import { useState } from 'react'
import { useUpdate, getUpdate, installUpdate as requestInstall, watchForRestart } from './useUpdate.js'

// Settings block for updates (SmokePublic only; see useUpdate.js).
export default function UpdatesSection() {
  const { update, setUpdate } = useUpdate()
  const [checkingUpdate, setCheckingUpdate] = useState(false)
  const [installingUpdate, setInstallingUpdate] = useState(false)
  const [updateNote, setUpdateNote] = useState('')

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
      setUpdateNote(`Smoke ${r.version} is installed and Smoke is restarting. This page reloads on its own when it is back.`)
      watchForRestart(r.version)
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
          <button className="btn btn-primary btn-sm" onClick={installUpdate} disabled={installingUpdate}>
            {installingUpdate ? 'Restarting…' : `Update to ${update.latest}`}
          </button>
        ) : (
          <button className="btn btn-secondary btn-sm" onClick={checkForUpdate} disabled={checkingUpdate}>
            {checkingUpdate ? 'Checking…' : 'Check for updates'}
          </button>
        )}
      </div>
      {updateNote && <div className="hint">{updateNote}</div>}
    </section>
  )
}
