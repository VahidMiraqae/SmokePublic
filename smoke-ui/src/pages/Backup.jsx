import { useEffect, useRef, useState } from 'react'
import { Download, Upload } from 'lucide-react'
import PageShell from '../components/PageShell.jsx'
import { absoluteUrl, backends, dataApi, syncApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { askConfirm } from '../lib/confirm.js'

const when = (t) => (t ? new Date(t).toLocaleString() : 'never')

const size = (bytes) => bytes >= 1048576
  ? `${(bytes / 1048576).toFixed(1)} MB`
  : `${Math.max(1, Math.round(bytes / 1024))} KB`

export default function Backup() {
  const toast = useToast()
  const input = useRef(null)
  const [busy, setBusy] = useState(false)
  const [sync, setSync] = useState(null)
  const [passphrase, setPassphrase] = useState('')
  const [accounts, setAccounts] = useState(null)
  const [copies, setCopies] = useState(null)
  const [copyFailure, setCopyFailure] = useState(null)
  const [copiedWorkspace, setCopiedWorkspace] = useState('')

  useEffect(() => {
    dataApi.snapshots()
      .then(r => { setCopies(r.copies || []); setCopyFailure(r.failure || null); setCopiedWorkspace(r.workspace || '') })
      .catch(() => setCopies([]))
  }, [])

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

  // The list the last toggle asked for, until the server confirms it. Saves run one after another, so an older answer
  // can never overwrite a newer choice, and a click made while a save is running builds on the latest list.
  const wanted = useRef(null)
  const saves = useRef(Promise.resolve())

  const toggleSection = async (key) => {
    const current = wanted.current ?? sync.sections
    const on = current.includes(key)
    if (!on && sync.available.find(s => s.key === key)?.sensitive
      && !(await askConfirm('This section holds passwords or card details. They are stored in your private GitHub repository, encrypted only if you set a passphrase. Sync it anyway?', { action: 'Sync it' }))) return
    const next = on ? current.filter(s => s !== key) : [...current, key]
    wanted.current = next
    // Show the choice at once and keep the other boxes usable; the server answers after saving the choice.
    setSync(s => ({ ...s, sections: next }))
    const confirmed = on ? [] : [key]
    saves.current = saves.current.then(async () => {
      try {
        const status = await syncApi.saveSections(next, confirmed)
        if (wanted.current === next) { wanted.current = null; setSync(status) }
      } catch (err) {
        toast(err.message, 'error')
        if (wanted.current === next) { wanted.current = null; setSync(await syncApi.status()) }
      }
    })
  }

  const syncNow = () => runSync(syncApi.syncNow, 'Synced')

  // Unlocks this PC, or turns encryption on for a repository that has none yet.
  const unlock = () => runSync(async () => {
    await syncApi.setPassphrase(passphrase)
    setPassphrase('')
    return syncApi.status()
  }, 'Passphrase saved')

  const resetEncryption = async () => {
    if (!(await askConfirm('Reset encryption on this PC? Synced data is written as plain text from now on, unless you set a passphrase again.', { action: 'Reset encryption' }))) return
    runSync(syncApi.forgetEncryption, 'Encryption reset')
  }

  const connect = (target, login) => runSync(() => syncApi.connect(target), `Connected as ${login}`)

  const disconnect = async () => {
    if (!(await askConfirm(`Disconnect ${sync.login}? Syncing stops on this PC. Nothing is deleted on GitHub.`, { action: 'Disconnect' }))) return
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
      toast(`Imported ${r.keys} data sets, ${r.notes} notes, ${r.shortcuts} shortcuts, ${r.trash} trash items, ${r.notifications} notifications. Reloading…`, 'success')
      setTimeout(() => window.location.reload(), 1200)
    } catch (err) {
      toast(`Import failed: ${err.message}`, 'error')
    } finally { setBusy(false) }
  }

  // A restore cannot happen while Smoke is running: it replaces the data the app holds open. So it is armed for the
  // next start, and Smoke restarts itself.
  const restore = async (c) => {
    if (!(await askConfirm(`Restore the copy from ${when(c.takenAtUtc)}? Smoke replaces this workspace's data with that copy, keeps the data it replaces in a folder beside it, and restarts.`, { action: 'Restore and restart' }))) return
    setBusy(true)
    dataApi.restoreSnapshot(c.folder)
      .then(() => toast('Smoke is restarting to restore that copy.', 'success'))
      .catch(err => { toast(err.message, 'error'); setBusy(false) })
  }

  return (
    <PageShell title="Backup" subtitle="Export this workspace's settings and lists to a file, restore a nightly copy, or sync with GitHub.">
      <div className="flex gap-8">
        <button className="btn btn-primary" onClick={() => window.open(absoluteUrl(backends.smoke, '/api/backup/export'))}><Download /> Export to a file</button>
        <button className="btn btn-secondary" disabled={busy} onClick={() => input.current.click()}><Upload /> Import backup</button>
        <input ref={input} type="file" accept="application/json,.json" hidden onChange={onFile} />
      </div>
      <p className="text-secondary" style={{ marginTop: 12 }}>
        The file holds the notes, shortcuts, todos, timers, clocks, stopwatches, saved requests, page settings, trash and notification history of this workspace. It is not encrypted, and it includes bank cards and saved SMTP passwords.
      </p>
      <p className="text-secondary" style={{ marginTop: 8 }}>
        Not in the file: the vault and deleted secrets, clipboard history, LAN messages, the downloads list, network usage, automation jobs and their history, and Hoster apps. The nightly copies below hold those.
      </p>
      <p className="text-secondary" style={{ marginTop: 8 }}>
        Import replaces todos, timers, clocks, stopwatches, saved requests and settings with the file’s copy, updates the notes and shortcuts it contains, and adds trash and notifications that are not already here.
      </p>

      {copies && (
        <div className="section">
          <div className="section-title">Copies on this PC</div>
          <p className="text-secondary" style={{ marginBottom: 8 }}>
            These are copies of the workspace in use{copiedWorkspace && <> (<strong>{copiedWorkspace}</strong>)</>}. Smoke copies every workspace on this PC separately; switch to another one to see or restore its copies.
          </p>
          {copyFailure && (copies.length === 0 || new Date(copyFailure.failedAtUtc) > new Date(copies[0].takenAtUtc)) && (
            <p className="text-secondary" style={{ marginBottom: 8 }}>
              The last attempt made no copy ({when(copyFailure.failedAtUtc)}): {copyFailure.reason}.
              {copyFailure.error ? ` (${copyFailure.error})` : ''} Smoke tries again within half an hour.
            </p>
          )}
          {copies.length === 0 ? (
            <p className="text-secondary">No copy has been made yet. Smoke takes one about a day after it starts, and keeps the newest few.</p>
          ) : (
            <>
              <p className="text-secondary" style={{ marginBottom: 8 }}>
                The copies include the databases. The newest was taken {when(copies[0].takenAtUtc)}.
              </p>
              <div className="check-list">
                {copies.map(c => (
                  <div key={c.folder} className="flex-between">
                    <span>
                      {when(c.takenAtUtc)}
                      <span className="check-hint">
                        {c.files} file(s), {size(c.bytes)}
                        {(c.unreadableFiles > 0 || c.unreadableDatabases > 0)
                          ? ` · left out: ${c.unreadableFiles} file(s), ${c.unreadableDatabases} database(s)`
                          : ''}
                      </span>
                    </span>
                    <button className="btn btn-secondary btn-sm" disabled={busy} onClick={() => restore(c)}>Restore</button>
                  </div>
                ))}
              </div>
            </>
          )}
        </div>
      )}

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

              {sync.recordMissing && (
                <div style={{ marginBottom: 12 }}>
                  <p className="text-secondary" style={{ marginBottom: 8 }}>The encryption record is missing on GitHub, so synced data cannot be read or written. If you deleted or recreated the repository, reset encryption on this PC to start again.</p>
                  <button className="btn btn-secondary btn-sm" disabled={busy} onClick={resetEncryption}>Reset encryption on this PC</button>
                </div>
              )}
              {sync.encryption === 'Locked' && !sync.recordMissing && (
                <div className="flex gap-8" style={{ marginBottom: 12 }}>
                  <input type="password" placeholder="Passphrase" value={passphrase} onChange={e => setPassphrase(e.target.value)} />
                  <button className="btn btn-primary btn-sm" disabled={busy || !passphrase} onClick={unlock}>Unlock sync</button>
                </div>
              )}
              {sync.encryption === 'Off' && (
                <div style={{ marginBottom: 12 }}>
                  <p className="text-secondary" style={{ marginBottom: 8 }}>Encrypt the synced data with a passphrase. Remember it: without it the GitHub copy cannot be read.</p>
                  <div className="flex gap-8">
                    <input type="password" placeholder="Passphrase" value={passphrase} onChange={e => setPassphrase(e.target.value)} />
                    <button className="btn btn-secondary btn-sm" disabled={busy || !passphrase} onClick={unlock}>Encrypt sync</button>
                  </div>
                </div>
              )}
              <p className="text-secondary" style={{ marginBottom: 8, marginTop: 12 }}>Choose what to keep in sync. Changes sync automatically. The vault is never synced.</p>
              <div className="check-list">
                {sync.available.map(s => (
                  <label key={s.key}>
                    <input type="checkbox" checked={sync.sections.includes(s.key)} onChange={() => toggleSection(s.key)} />
                    <span>
                      {s.label}
                      <span className="check-hint">{s.description}</span>
                    </span>
                  </label>
                ))}
              </div>

              <div className="flex-between" style={{ marginTop: 12 }}>
                <span className="text-secondary">Last synced: {when(sync.lastSync)}</span>
                <button className="btn btn-secondary btn-sm" disabled={busy} onClick={syncNow}>Sync now</button>
              </div>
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
