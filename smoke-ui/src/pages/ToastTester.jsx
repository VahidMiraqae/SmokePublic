import { useState } from 'react'
import { Send } from 'lucide-react'
import { smokeApi } from '../api.js'
import { useAsyncAction } from '../lib/useAsyncAction.js'

export default function ToastTester() {
  const [title, setTitle] = useState('Smoke')
  const [body, setBody] = useState('Hello from the Smoke web UI.')
  const [status, setStatus] = useState(null)

  const { busy, run } = useAsyncAction()
  const send = () => run(() => smokeApi.showToast(title, body), {
    onSuccess: () => setStatus('Toast sent.'),
    onError: (e) => setStatus(`Failed: ${e.message}`),
  })

  return (
    <div>
      <div className="page-header">
        <div>
          <h1>Toast</h1>
          <div className="subtitle">Send a toast through Smoke's native host.</div>
        </div>
        <button className="btn btn-primary btn-icon" onClick={send} disabled={busy} title="Send toast"><Send /></button>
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
