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

  // A change that does not restart Smoke: refresh the status.
  const afterAction = (promise, done) => {
    setBusy(true)
    promise
      .then(async () => { setSync(await syncApi.status()); if (done) toast(done, 'success') })
      .catch(err => toast(err.message, 'error'))
      .finally(() => setBusy(false))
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
    const on = sync.sections.includes(key)
    if (!on && sync.available.find(s => s.key === key)?.sensitive
      && !window.confirm('This section holds passwords or card details. They are stored in plain text in your private GitHub repository. Sync it anyway?')) return
    const next = on ? sync.sections.filter(s => s !== key) : [...sync.sections, key]
    runSync(() => syncApi.saveSections(next, on ? [] : [key]))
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

              <p className="text-secondary" style={{ marginBottom: 8, marginTop: 12 }}>Choose what to keep in sync. Changes sync automatically. The vault is never synced.</p>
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
