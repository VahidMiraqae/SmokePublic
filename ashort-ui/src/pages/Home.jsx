import { useEffect, useState } from 'react'
import { Copy, Check, Workflow } from 'lucide-react'
import { probeBackends } from '../api.js'

const MANAGER_OPENAPI = 'http://127.0.0.1:5252/swagger/v1/swagger.json'

function CopyPath({ path }) {
  const [copied, setCopied] = useState(false)

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(path)
      setCopied(true)
      setTimeout(() => setCopied(false), 1500)
    } catch {
      // Clipboard may be blocked; the path is still selectable.
    }
  }

  return (
    <span className="spec-path">
      <span className="spec-path-text">{path}</span>
      <button className="btn btn-ghost btn-icon btn-sm" onClick={copy} title={copied ? 'Copied' : 'Copy API spec path'}>
        {copied ? <Check /> : <Copy />}
      </button>
    </span>
  )
}

function ServiceRow({ icon: Icon, name, detail, spec, online }) {
  return (
    <div className="list-row">
      <div className="flex gap-12 items-center">
        <Icon className="icon-muted" />
        <div>
          <div>{name}</div>
          <div className="text-secondary">{detail}</div>
          <div className="mt-8"><CopyPath path={spec} /></div>
        </div>
      </div>
      <span className="flex gap-6 items-center text-secondary">
        <span className={`dot${online ? ' running' : ''}`} />
        {online === null ? '\u2026' : online ? 'online' : 'offline'}
      </span>
    </div>
  )
}

export default function Home() {
  const [managerOnline, setManagerOnline] = useState(null)

  useEffect(() => {
    probeBackends().then((r) => setManagerOnline(r.manager))
  }, [])

  return (
    <div>
      <div className="page-header">
        <div>
          <h1>Home</h1>
          <div className="subtitle">Services available in this app.</div>
        </div>
      </div>

      <div className="section">
        <div className="list">
          <ServiceRow
            icon={Workflow}
            name="Automation Manager"
            detail={"Jobs & sessions · port 5252"}
            spec={MANAGER_OPENAPI}
            online={managerOnline}
          />
        </div>
        {managerOnline === false && (
          <p className="text-secondary mt-8">The service is not installed or not running.</p>
        )}
      </div>
    </div>
  )
}
