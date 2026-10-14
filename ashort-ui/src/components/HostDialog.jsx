import { useState } from 'react'
import { FolderGit2, Hash, Check, X } from 'lucide-react'
import Dialog from './Dialog.jsx'
import DirectoryPicker from './DirectoryPicker.jsx'

// Dialog to create a host (port + project directory) or edit an existing one.
// `host` is null when creating.
export default function HostDialog({ host, onSave, onClose, busy }) {
  const editing = host != null
  const [port, setPort] = useState(editing ? String(host.port) : '')
  const [projectDirectory, setProjectDirectory] = useState(host?.projectDirectory || '')
  const [error, setError] = useState(null)

  async function submit() {
    const parsed = parseInt(port, 10)
    if (!Number.isInteger(parsed) || parsed < 1 || parsed > 65535) {
      setError('Enter a valid port (1-65535).')
      return
    }
    await onSave({ port: parsed, projectDirectory: projectDirectory.trim() })
  }

  return (
    <Dialog
      title={editing ? `Host settings \u2014 port ${host.port}` : 'New host'}
      onClose={onClose}
      footer={
        <>
          <button className="btn btn-secondary btn-icon" onClick={onClose} title="Cancel"><X /></button>
          <button className="btn btn-primary btn-icon" onClick={submit} disabled={busy} title={editing ? 'Save' : 'Create'}>
            <Check />
          </button>
        </>
      }
    >
      <div className="field">
        <label className="flex gap-6 items-center"><Hash className="icon-muted" /> Port</label>
        <input
          type="number"
          value={port}
          onChange={(e) => setPort(e.target.value)}
          disabled={editing}
          placeholder="5000"
        />
        {editing && <div className="hint">The port cannot be changed after creation.</div>}
      </div>

      <div className="field">
        <label className="flex gap-6 items-center"><FolderGit2 className="icon-muted" /> Project directory</label>
        <DirectoryPicker value={projectDirectory} onChange={setProjectDirectory} placeholder="Paste or browse to a project folder" />
      </div>

      {error && <div className="text-secondary" style={{ color: 'var(--danger)' }}>{error}</div>}
    </Dialog>
  )
}
