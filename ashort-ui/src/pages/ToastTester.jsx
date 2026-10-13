import { useState } from 'react'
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
      <h1>Toast Tester</h1>
      <p className="muted">Sends a toast through AShort's native host.</p>

      <label>
        Title
        <input value={title} onChange={(e) => setTitle(e.target.value)} />
      </label>
      <label>
        Body
        <textarea rows={4} value={body} onChange={(e) => setBody(e.target.value)} />
      </label>

      <button onClick={send}>Send Toast</button>
      {status && <p className="muted">{status}</p>}
    </div>
  )
}
