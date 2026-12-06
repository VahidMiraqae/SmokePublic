import { useEffect, useRef, useState } from 'react'
import { Download, Upload } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import { absoluteUrl, backends, dataApi, syncApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'

const when = (t) => (t ? new Date(t).toLocaleString() : 'never')

export default function Backup() {
  const toast = useToast()
  const input = useRef(null)
  const [busy, setBusy] = useState(false)
  const [sync, setSync] = useState(null)
  const [accounts, setAccounts] = useState(null)

  useEffect(() => {
    syncApi.status().then(setSync).catch(err => toast(`GitHub sync: ${err.message}`, 'error'))
  }, [])

  // The account list is only needed while no account is connected.
  useEffect(() => {
    if (!sync || sync.connected || !sync.gitInstalled) return
    syncApi.accounts().then(r => setAccounts(r.accounts)).catch(err => toast(err.message, 'error'))
  }, [sync?.connected, sync?.gitInstalled])

  const [remote, setRemote] = useState(null)
  const [newName, setNewName] = useState('')

  const loadRemote = () => syncApi.workspaces().then(r => setRemote(r.items)).catch(err => toast(err.message, 'error'))
  useEffect(() => { if (sync?.connected) loadRemote() }, [sync?.connected, sync?.linked])

  // A change that does not restart Smoke: refresh the status and the GitHub list.
  const afterAction = (promise, done) => {
    setBusy(true)
    promise
      .then(async () => { setSync(await syncApi.status()); await loadRemote(); if (done) toast(done, 'success') })
      .catch(err => toast(err.message, 'error'))
      .finally(() => setBusy(false))
  }

  // Loading or creating a workspace restarts Smoke into it.
  const restartInto = (promise, message) => {
    setBusy(true)
    promise.then(() => toast(message, 'success')).catch(err => { setBusy(false); toast(err.message, 'error') })
  }

  const loadWs = (w) => restartInto(syncApi.loadWorkspace(w.id), `Restarting Smoke for "${w.name}"…`)
  const createWs = () => restartInto(syncApi.createWorkspace(newName.trim()), `Restarting Smoke for "${newName.trim()}"…`)
  const publishWs = () => afterAction(
    syncApi.publishWorkspace(newName.trim()).then(() => setNewName('')),
    'Published this workspace to GitHub.',
  )
  const renameWs = (w) => {
    const name = window.prompt('New name for this workspace on GitHub', w.name)
    if (!name || name.trim() === w.name) return
    afterAction(syncApi.renameWorkspace(w.id, name.trim()), 'Renamed.')
  }
  const deleteWs = (w) => {
    if (!window.confirm(`Delete "${w.name}" from GitHub? It disappears for every PC. The local copy on this PC is kept.`)) return
    afterAction(syncApi.deleteWorkspace(w.id), 'Deleted from GitHub.')
  }
  const resolve = (section, useGitHub) => afterAction(syncApi.resolve(section, useGitHub), 'Resolved.')

  // Runs a sync action and keeps the status it returns.
  const runSync = async (action, message) => {
    setBusy(true)
    try {
      setSync(await action())
      if (message) toast(message, 'success')
    } catch (err) {
      toast(err.message, 'error')
    } finally { setBusy(false) }
  }

  const toggleSection = (key) => {
    const next = sync.sections.includes(key) ? sync.sections.filter(s => s !== key) : [...sync.sections, key]
    runSync(() => syncApi.saveSections(next))
  }

  const connect = (target, login) => runSync(() => syncApi.connect(target), `Connected as ${login}`)

  const disconnect = () => {
    if (!window.confirm(`Disconnect ${sync.login}? Syncing stops on this PC. Nothing is deleted on GitHub.`)) return
    runSync(syncApi.disconnect, 'Disconnected')
  }

  const signIn = () => runSync(async () => {
    await syncApi.signIn()
    setAccounts((await syncApi.accounts()).accounts)
    return syncApi.status()
  }, 'Signed in to GitHub')

  const onFile = async (e) => {
    const f = e.target.files[0]
    e.target.value = ''
    if (!f) return
    setBusy(true)
    try {
      const r = await dataApi.importBackup(JSON.parse(await f.text()))
      toast(`Imported ${r.keys} data sets, ${r.notes} notes, ${r.shortcuts} shortcuts. Reloading…`, 'success')
      setTimeout(() => window.location.reload(), 1200)
    } catch (err) {
      toast(`Import failed: ${err.message}`, 'error')
    } finally { setBusy(false) }
  }

  return (
    <PageShell title="Backup" subtitle="Export or restore notes, shortcuts, todos, timers, clocks, stopwatches and saved HTTP requests in one file.">
      <div className="flex gap-8">
        <button className="btn btn-primary" onClick={() => window.open(absoluteUrl(backends.smoke, '/api/backup/export'))}><Download /> Export everything</button>
        <button className="btn btn-secondary" disabled={busy} onClick={() => input.current.click()}><Upload /> Import backup</button>
        <input ref={input} type="file" accept="application/json,.json" hidden onChange={onFile} />
      </div>
      <p className="text-secondary" style={{ marginTop: 12 }}>
        Import replaces todos, timers, clocks, stopwatches and saved requests with the file’s copy, and adds notes and shortcuts that are not already here. The vault is not included in backups.
      </p>

      {sync && (
        <div className="section">
          <div className="section-title">GitHub sync</div>

          {!sync.gitInstalled && (
            <p className="text-secondary">Sync uses the GitHub login that Git has on this PC. Install Git for Windows from git-scm.com, then reload this page.</p>
          )}

          {sync.gitInstalled && !sync.connected && (
            <>
              <p className="text-secondary">Choose the GitHub account on this PC to sync with.</p>
              {accounts && accounts.length === 0 && (
                <>
                  <p className="text-secondary">No GitHub account was found on this PC.</p>
                  <button className="btn btn-primary" disabled={busy} onClick={signIn}>Sign in to GitHub</button>
                </>
              )}
              {accounts && accounts.length > 0 && (
                <div className="check-list">
                  {accounts.map(a => (
                    <div key={a.target} className="flex-between">
                      <span>{a.login}</span>
                      <button className="btn btn-primary btn-sm" disabled={busy} onClick={() => connect(a.target, a.login)}>Connect</button>
                    </div>
                  ))}
                </div>
              )}
            </>
          )}

          {sync.connected && (
            <>
              <div className="flex-between" style={{ marginBottom: 12 }}>
                <span>Connected as <strong>{sync.login}</strong> · private repository {sync.repo}</span>
                <button className="btn btn-secondary btn-sm" disabled={busy} onClick={disconnect}>Disconnect</button>
              </div>

              <div className="section-title" style={{ marginTop: 4 }}>Workspaces on GitHub</div>
              {!sync.linked && (
                <p className="text-secondary">This workspace is not linked yet. Load a GitHub workspace, or publish this one as a new workspace.</p>
              )}
              {remote && remote.length > 0 && (
                <div className="check-list">
                  {remote.map(w => (
                    <div key={w.id} className="flex-between">
                      <span>
                        {w.name}
                        {w.active && <span className="check-hint"> · used on this PC</span>}
                      </span>
                      <span className="flex gap-8">
                        {!w.active && (
                          <button className="btn btn-primary btn-sm" disabled={busy} onClick={() => loadWs(w)}>{w.loaded ? 'Open' : 'Load'}</button>
                        )}
                        <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => renameWs(w)}>Rename</button>
                        <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => deleteWs(w)}>Delete</button>
                      </span>
                    </div>
                  ))}
                </div>
              )}
              {remote && remote.length === 0 && <p className="text-secondary">No workspaces on GitHub yet.</p>}
              <div className="flex gap-8" style={{ marginTop: 8 }}>
                <input className="input" value={newName} maxLength={50} placeholder="Workspace name" aria-label="Workspace name"
                  onChange={e => setNewName(e.target.value)} />
                <button className="btn btn-secondary" disabled={busy || !newName.trim()} onClick={createWs}>Create and load</button>
                {!sync.linked && (
                  <button className="btn btn-primary" disabled={busy || !newName.trim()} onClick={publishWs}>Publish this workspace</button>
                )}
              </div>

              <p className="text-secondary" style={{ marginBottom: 8 }}>Choose what to keep in sync. Changes sync automatically. The vault is never synced.</p>
              <div className="check-list">
                {sync.available.map(s => (
                  <label key={s.key}>
                    <input type="checkbox" disabled={busy} checked={sync.sections.includes(s.key)} onChange={() => toggleSection(s.key)} />
                    <span>
                      {s.label}
                      <span className="check-hint">{s.description}</span>
                    </span>
                  </label>
                ))}
              </div>

              <p className="text-secondary" style={{ marginTop: 12 }}>Last synced: {when(sync.lastSync)}</p>
              {sync.lastError && <p className="text-secondary">Sync problem: {sync.lastError}</p>}
              {sync.conflicts.length > 0 && (
                <div style={{ marginTop: 8 }}>
                  <p className="text-secondary">Changed on both sides, so nothing was overwritten. Choose which copy to keep.</p>
                  {sync.conflicts.map(s => (
                    <div key={s} className="flex-between">
                      <span>{s}</span>
                      <span className="flex gap-8">
                        <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => resolve(s, true)}>Keep GitHub's</button>
                        <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => resolve(s, false)}>Keep this PC's</button>
                      </span>
                    </div>
                  ))}
                </div>
              )}
            </>
          )}
        </div>
      )}
    </PageShell>
  )
}
