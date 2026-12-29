import { useState } from 'react'
import Dialog from './Dialog.jsx'
import DirectoryPicker from './DirectoryPicker.jsx'
import ErrorText from './ErrorText.jsx'
import Field from './Field.jsx'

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
          <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
          <button className="btn btn-primary" onClick={submit} disabled={busy}>{editing ? 'Save' : 'Create'}</button>
        </>
      }
    >
      <Field label="Port" note={editing && 'The port cannot be changed after creation.'}>
        <input
          type="number"
          value={port}
          onChange={(e) => setPort(e.target.value)}
          disabled={editing}
          placeholder="5000"
        />
      </Field>

      <Field label="Project directory">
        <DirectoryPicker value={projectDirectory} onChange={setProjectDirectory} placeholder="Paste or browse to a project folder" />
      </Field>

      <ErrorText message={error} />
    </Dialog>
  )
}
