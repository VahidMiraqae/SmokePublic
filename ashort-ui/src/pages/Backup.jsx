import { useRef, useState } from 'react'
import { Download, Upload } from 'lucide-react'
import PageHeader from '../components/PageHeader.jsx'
import { absoluteUrl, backends, dataApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'

export default function Backup() {
  const toast = useToast()
  const input = useRef(null)
  const [busy, setBusy] = useState(false)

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
        <button className="btn btn-primary" onClick={() => window.open(absoluteUrl(backends.ashort, '/api/backup/export'))}><Download /> Export everything</button>
        <button className="btn btn-secondary" disabled={busy} onClick={() => input.current.click()}><Upload /> Import backup</button>
        <input ref={input} type="file" accept="application/json,.json" hidden onChange={onFile} />
      </div>
      <p className="text-secondary" style={{ marginTop: 12 }}>
        Import replaces todos, timers, clocks, stopwatches and saved requests with the file’s copy, and adds notes and shortcuts that are not already here. The vault is not included in backups.
      </p>
    </>
  )
}
