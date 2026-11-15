import { useRef, useState } from 'react'
import { Play, ScanSearch, Square } from 'lucide-react'
import { smtpApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import PageHeader from '../components/PageHeader.jsx'

const STORAGE_KEY = 'ashort.smtp.form'

const defaults = {
  host: '',
  port: 587,
  security: 'starttls',
  minTls: '1.2',
  validateCertificate: true,
  authenticate: false,
  username: '',
  password: '',
  send: true,
  from: '',
  to: '',
  subject: 'AShort SMTP test',
  body: 'This is a test message sent by AShort.',
  htmlBody: false,
  timeoutSeconds: 20,
}

function load() {
  try {
    // The password is never persisted.
    return { ...defaults, ...JSON.parse(localStorage.getItem(STORAGE_KEY) || '{}'), password: '' }
  } catch {
    return defaults
  }
}

const presets = [
  { label: 'STARTTLS 587', port: 587, security: 'starttls' },
  { label: 'SSL/TLS 465', port: 465, security: 'tls' },
  { label: 'Plain 25', port: 25, security: 'none' },
]

export default function Smtp() {
  const [form, setForm] = useState(load)
  const [result, setResult] = useState(null)
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  const set = (key, value) => setForm((f) => ({ ...f, [key]: value }))
  const text = (key) => ({ value: form[key], onChange: (e) => set(key, e.target.value) })
  const check = (key) => ({ checked: form[key], onChange: (e) => set(key, e.target.checked) })

  const [scan, setScan] = useState(null)
  const [scanning, setScanning] = useState(false)
  const cancelRef = useRef(false)

  // Every valid combination: no TLS has no TLS version; STARTTLS and implicit TLS
  // are tried with each minimum version. Probe only (nothing is sent).
  async function scanAll() {
    if (!form.host.trim() || scanning) return
    const ports = [...new Set([25, 465, 587, 2525, Number(form.port) || 587])]
    const combos = []
    for (const port of ports) {
      combos.push({ port, security: 'none', minTls: null })
      for (const security of ['starttls', 'tls'])
        for (const minTls of ['1.3', '1.2', 'any']) combos.push({ port, security, minTls })
    }
    const rows = combos.map((c) => ({ ...c, state: 'pending' }))
    cancelRef.current = false
    setScan(rows)
    setScanning(true)
    let next = 0
    const worker = async () => {
      while (next < combos.length && !cancelRef.current) {
        const i = next++
        const c = combos[i]
        try {
          const r = await smtpApi.test({
            ...form, ...c, minTls: c.minTls || 'any', send: false,
            timeoutSeconds: Number(form.timeoutSeconds) || 20,
          })
          rows[i] = { ...c, state: r.success ? 'ok' : 'fail', result: r }
        } catch (e) {
          rows[i] = { ...c, state: 'fail', error: e.message }
        }
        setScan([...rows])
      }
    }
    await Promise.all([worker(), worker(), worker(), worker()])
    if (cancelRef.current) {
      for (let i = 0; i < rows.length; i++)
        if (rows[i].state === 'pending') rows[i] = { ...rows[i], state: 'cancelled' }
      setScan([...rows])
    }
    setScanning(false)
  }

  const valid = form.host.trim() && (!form.send || (form.from.trim() && form.to.trim()))

  async function start() {
    if (!valid) return
    const { password, ...persist } = form
    try { localStorage.setItem(STORAGE_KEY, JSON.stringify(persist)) } catch { /* ignore */ }
    setResult(null)
    await run(
      () => smtpApi.test({ ...form, port: Number(form.port) || 25, timeoutSeconds: Number(form.timeoutSeconds) || 20 }),
      { onSuccess: setResult },
    )
  }

  return (
    <div>
      <PageHeader
        title="SMTP"
        subtitle="Test an SMTP server and see every step of the conversation."
        actions={
          <>
            {scanning && (
              <button className="btn btn-secondary" onClick={() => { cancelRef.current = true }}
                title="Stop starting new tests (running ones finish)">
                <Square /> Stop
              </button>
            )}
            <button className="btn btn-secondary" onClick={scanAll} disabled={!form.host.trim() || scanning || busy}
              title="Probe every valid port / security / TLS version combination">
              <ScanSearch /> {scanning ? 'Scanning…' : 'Test all configurations'}
            </button>
            <button className="btn btn-primary" onClick={start} disabled={!valid || busy}>
            <Play /> {busy ? 'Testing…' : 'Run test'}
            </button>
          </>
        }
      />

      <div className="section">
        <h2 className="section-title">Server</h2>
        <div className="grid-2">
          <div className="field">
            <label>Host</label>
            <input {...text('host')} placeholder="smtp.example.com" autoFocus />
          </div>
          <div className="field">
            <label>Port</label>
            <input type="number" {...text('port')} />
          </div>
          <div className="field">
            <label>Security</label>
            <select {...text('security')}>
              <option value="starttls">STARTTLS</option>
              <option value="tls">SSL/TLS (implicit)</option>
              <option value="none">None</option>
            </select>
          </div>
          <div className="field">
            <label>Minimum TLS version</label>
            <select {...text('minTls')} disabled={form.security === 'none'}>
              <option value="1.3">1.3</option>
              <option value="1.2">1.2</option>
              <option value="any">Any</option>
            </select>
          </div>
          <div className="field">
            <label>Timeout (seconds)</label>
            <input type="number" min="1" max="120" {...text('timeoutSeconds')} />
          </div>
        </div>
        <div className="flex gap-6 wrap">
          {presets.map((p) => (
            <button
              key={p.label}
              type="button"
              className="btn btn-secondary btn-sm"
              onClick={() => setForm((f) => ({ ...f, port: p.port, security: p.security }))}
            >
              {p.label}
            </button>
          ))}
        </div>
        <label className="flex gap-8 items-center mt-8">
          <input type="checkbox" {...check('validateCertificate')} disabled={form.security === 'none'} />
          Validate certificate
        </label>
      </div>

      <div className="section">
        <h2 className="section-title">
          <label className="flex gap-8 items-center">
            <input type="checkbox" {...check('authenticate')} /> Authenticate
          </label>
        </h2>
        {form.authenticate && (
          <div className="grid-2">
            <div className="field">
              <label>Username</label>
              <input {...text('username')} autoComplete="off" />
            </div>
            <div className="field">
              <label>Password</label>
              <input type="password" {...text('password')} autoComplete="new-password" />
            </div>
          </div>
        )}
      </div>

      <div className="section">
        <h2 className="section-title">
          <label className="flex gap-8 items-center">
            <input type="checkbox" {...check('send')} /> Send a test message
          </label>
        </h2>
        <div className="hint">Off: only connect, negotiate TLS and authenticate.</div>
        {form.send && (
          <>
            <div className="grid-2 mt-8">
              <div className="field">
                <label>From</label>
                <input {...text('from')} placeholder="me@example.com" />
              </div>
              <div className="field">
                <label>To</label>
                <input {...text('to')} placeholder="you@example.com" />
              </div>
            </div>
            <div className="field">
              <label>Subject</label>
              <input {...text('subject')} />
            </div>
            <div className="field">
              <label>Body</label>
              <textarea rows={4} {...text('body')} />
            </div>
            <label className="flex gap-8 items-center">
              <input type="checkbox" {...check('htmlBody')} /> Body is HTML
            </label>
          </>
        )}
      </div>

      {scan && <ScanResults rows={scan} />}
      {result && <Result result={result} />}
    </div>
  )
}

const secLabel = { none: 'None', starttls: 'STARTTLS', tls: 'SSL/TLS' }

function ScanResults({ rows }) {
  const done = rows.filter((r) => r.state !== 'pending' && r.state !== 'cancelled').length
  const cancelled = rows.filter((r) => r.state === 'cancelled').length
  const ok = rows.filter((r) => r.state === 'ok').length
  return (
    <div className="section">
      <h2 className="section-title">All configurations ({done}/{rows.length} tested, {ok} working{cancelled > 0 && `, ${cancelled} cancelled`})</h2>
      <div className="list">
        {rows.map((r, i) => {
          const res = r.result
          const failed = res?.steps?.find((s) => !s.ok)
          const detail = r.state === 'ok'
            ? [res.server?.tls && `${res.server.tls.protocol} · ${res.server.tls.cipher}`, res.server?.esmtp?.length && res.server.esmtp.join(', ')].filter(Boolean).join(' — ')
            : r.error || (failed && `${failed.name}${failed.code != null ? ` ${failed.code}` : ''}: ${failed.detail}`) || ''
          return (
            <div key={i} className="list-row" style={{ alignItems: 'flex-start' }}>
              <div style={{ minWidth: 0, flex: 1 }}>
                <div>
                  {r.state === 'pending' ? '…' : r.state === 'cancelled' ? '–' : r.state === 'ok' ? '✓' : '✗'} Port {r.port} · {secLabel[r.security]}
                  {r.minTls && ` · TLS ≥ ${r.minTls}`}
                  {res && <span className="text-secondary"> · {res.durationMs} ms</span>}
                </div>
                {detail && (
                  <div className="mono text-secondary" style={{ whiteSpace: 'pre-wrap', wordBreak: 'break-word' }}>
                    {detail}
                  </div>
                )}
              </div>
            </div>
          )
        })}
      </div>
    </div>
  )
}

function Result({ result }) {
  const { server } = result
  const tls = server?.tls
  const cert = tls?.certificate
  return (
    <div className="section">
      <h2 className="section-title">Result</h2>
      <p style={{ fontWeight: 600, color: result.success ? 'var(--success, #16a34a)' : 'var(--danger, #dc2626)' }}>
        {result.success ? 'Success' : 'Failed'} — {result.summary} ({result.durationMs} ms)
      </p>
      {result.diagnosis && <p>{result.diagnosis}</p>}

      <div className="list mt-8">
        {result.steps.map((s, i) => (
          <div key={i} className="list-row" style={{ alignItems: 'flex-start' }}>
            <div style={{ minWidth: 0, flex: 1 }}>
              <div>
                {s.ok ? '✓' : '✗'} {s.name}
                {s.code != null && <span className="text-secondary"> · {s.code}</span>}
                <span className="text-secondary"> · {s.durationMs} ms</span>
              </div>
              {s.detail && (
                <pre className="mono text-secondary" style={{ margin: '4px 0 0', whiteSpace: 'pre-wrap', wordBreak: 'break-word' }}>
                  {s.detail}
                </pre>
              )}
            </div>
          </div>
        ))}
      </div>

      {server && (
        <div className="mt-8 text-secondary">
          <div>Address: {server.host}:{server.port}{server.resolvedIp && ` (${server.resolvedIp})`}</div>
          {server.esmtp?.length > 0 && <div>Capabilities: {server.esmtp.join(', ')}</div>}
          {tls && <div>TLS: {tls.protocol} · {tls.cipher}</div>}
          {cert && (
            <>
              <div>Certificate: {cert.subject}</div>
              <div>Issuer: {cert.issuer}</div>
              <div>Valid: {cert.notBefore} → {cert.notAfter} ({cert.validAtTestTime ? 'valid now' : 'NOT valid now'})</div>
              {cert.san.length > 0 && <div>SAN: {cert.san.join(', ')}</div>}
              <div>Chain: {cert.chainStatus}</div>
              <div>Thumbprint: {cert.thumbprint}</div>
            </>
          )}
        </div>
      )}
    </div>
  )
}
