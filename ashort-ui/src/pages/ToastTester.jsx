import { useState } from 'react'
import { Send } from 'lucide-react'
import { ashortApi } from '../api.js'

export default function ToastTester() {
  const [title, setTitle] = useState('AShort')
  const [body, setBody] = useState('Hello from the AShort web UI.')
  const [status, setStatus] = useState(null)

  const send = async () => {
    try {
      await ashortApi.showToast(title, body)
      setStatus('Toast sent.')
    } catch (e) {
      setStatus(`Failed: ${e.message}`)
    }
  }

  return (
    <div>
      <div className="page-header">
        <div>
          <h1>Toast</h1>
          <div className="subtitle">Send a toast through AShort's native host.</div>
        </div>
        <button className="btn btn-primary btn-icon" onClick={send} title="Send toast"><Send /></button>
      </div>

      <div className="field">
        <label>Title</label>
        <input value={title} onChange={(e) => setTitle(e.target.value)} />
      </div>
      <div className="field">
        <label>Body</label>
        <textarea rows={3} value={body} onChange={(e) => setBody(e.target.value)} />
      </div>

      {status && <p className="text-secondary">{status}</p>}
    </div>
  )
}
