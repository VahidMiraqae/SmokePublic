import { useState } from 'react'
import { Send } from 'lucide-react'
import { smokeApi } from '../api.js'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import PageShell from '../components/PageShell.jsx'
import Field from '../components/Field.jsx'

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
    <PageShell
      title="Toast"
      subtitle="Send a toast through Smoke's native host."
      actions={<button className="btn btn-primary" onClick={send} disabled={busy}><Send /> Send toast</button>}
    >
    <div className="form-section">
      <Field label="Title"><input value={title} onChange={(e) => setTitle(e.target.value)} /></Field>
      <Field label="Body"><textarea rows={3} value={body} onChange={(e) => setBody(e.target.value)} /></Field>

      {status && <p className="text-secondary">{status}</p>}
    </div>
    </PageShell>
  )
}
