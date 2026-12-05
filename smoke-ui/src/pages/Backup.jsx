import { useEffect, useRef, useState } from 'react'
import { Download, Upload } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import { absoluteUrl, backends, dataApi, syncApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'

export default function Backup() {
  const toast = useToast()
  const input = useRef(null)
  const [busy, setBusy] = useState(false)
  const [sync, setSync] = useState(null)

  useEffect(() => {
    syncApi.status().then(setSync).catch(err => toast(`GitHub sync: ${err.message}`, 'error'))
  }, [])

  // Runs a sync action, keeps the status it returns and reports whether it worked.
  const runSync = async (action, message) => {
    setBusy(true)
    try {
      setSync(await action())
      if (message) toast(message, 'success')
      return true
    } catch (err) {
      toast(err.message, 'error')
      return false
    } finally { setBusy(false) }
  }

  const toggleSection = (name) => {
    const next = sync.sections.includes(name) ? sync.sections.filter(s => s !== name) : [...sync.sections, name]
    runSync(() => syncApi.saveSections(next))
  }

  const pull = async () => {
    if (!window.confirm('Pull replaces the selected data sets here with the copy on GitHub. Continue?')) return
    if (await runSync(syncApi.pull, 'Pulled from GitHub. Reloading…')) setTimeout(() => window.location.reload(), 1200)
  }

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
    <>
      <PageHeader title="Backup" subtitle="Export or restore notes, shortcuts, todos, timers, clocks, stopwatches and saved HTTP requests in one file." />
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
            <p className="text-secondary">Connect uses the GitHub account Git has on this PC. If none is signed in, Git will ask you to sign in.</p>
          )}
          {sync.gitInstalled && !sync.connected && (
            <button className="btn btn-primary" disabled={busy} onClick={() => runSync(syncApi.connect, 'Connected to GitHub')}>Connect</button>
          )}
          {sync.connected && (
            <>
              <p className="text-secondary">Private repository {sync.owner}/{sync.repo}. Choose what to sync. The vault is never synced.</p>
              <div className="form-checks">
                {sync.available.map(name => (
                  <label key={name}>
                    <input type="checkbox" disabled={busy} checked={sync.sections.includes(name)} onChange={() => toggleSection(name)} /> {name}
                  </label>
                ))}
              </div>
              <div className="flex gap-8">
                <button className="btn btn-primary" disabled={busy || sync.sections.length === 0} onClick={() => runSync(syncApi.push, 'Pushed to GitHub')}><Upload /> Push to GitHub</button>
                <button className="btn btn-secondary" disabled={busy || sync.sections.length === 0} onClick={pull}><Download /> Pull from GitHub</button>
              </div>
              <p className="text-secondary" style={{ marginTop: 12 }}>
                Last push: {sync.lastPush ? new Date(sync.lastPush).toLocaleString() : 'never'} · Last pull: {sync.lastPull ? new Date(sync.lastPull).toLocaleString() : 'never'}
              </p>
            </>
          )}
        </div>
      )}
    </>
  )
}
