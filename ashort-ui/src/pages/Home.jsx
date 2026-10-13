import { useEffect, useState } from 'react'
import { probeBackends, ashortApi } from '../api.js'

const MANAGER_BASE = 'http://127.0.0.1:5252'
const SWAGGER_UI = `${MANAGER_BASE}/swagger`
const OPENAPI_JSON = `${MANAGER_BASE}/swagger/v1/swagger.json`

function LinkRow({ label, url, description }) {
  const [copied, setCopied] = useState(false)

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(url)
      setCopied(true)
      setTimeout(() => setCopied(false), 1500)
    } catch {
      // Clipboard may be blocked; the field is still selectable.
    }
  }

  return (
    <div className="form-group">
      <label>{label}</label>
      <div className="flex gap-8">
        <input readOnly value={url} onFocus={(e) => e.target.select()} />
        <button className="btn btn-outline btn-sm" onClick={copy}>{copied ? 'Copied' : 'Copy'}</button>
        <a className="btn btn-primary btn-sm" href={url} target="_blank" rel="noreferrer">Open</a>
      </div>
      {description && <span className="text-secondary">{description}</span>}
    </div>
  )
}

export default function Home() {
  const [backends, setBackends] = useState({ manager: null, ashort: null })
  const [info, setInfo] = useState(null)

  useEffect(() => {
    probeBackends().then(setBackends)
    ashortApi.getInfo().then(setInfo).catch(() => {})
  }, [])

  const badge = (ok) => (
    <span className={ok ? 'badge ok' : 'badge down'}>{ok ? 'online' : 'offline'}</span>
  )

  return (
    <div>
      <h1>Home</h1>
      <p className="muted">Two backends power this UI. Each is independent.</p>

      <div className="cards">
        <div className="card">
          <h2>AShort {backends.ashort !== null && badge(backends.ashort)}</h2>
          <p className="muted">Native host API (port 5253)</p>
          {info && <p>Version {info.version}</p>}
        </div>
        <div className="card">
          <h2>Automation Manager {backends.manager !== null && badge(backends.manager)}</h2>
          <p className="muted">Jobs &amp; sessions (port 5252)</p>
          {backends.manager === false && (
            <p className="muted">Service not installed or not running.</p>
          )}
        </div>
      </div>

      <div className="card" style={{ marginTop: 16 }}>
        <div className="card-header">Automation Manager API</div>
        <p className="muted">Give these to an AI agent so it can create and manage jobs.</p>
        <LinkRow
          label="Swagger UI"
          url={SWAGGER_UI}
          description="Interactive API docs (requires the service to be running)."
        />
        <LinkRow
          label="OpenAPI JSON"
          url={OPENAPI_JSON}
          description="Machine-readable spec - best for pasting into an AI agent."
        />
      </div>
    </div>
  )
}
