import { useRef, useState } from 'react'
import { Copy, Eye, EyeOff, Pencil, Play, Plus, Save, ScanSearch, Square, Trash2 } from 'lucide-react'
import { smtpApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import { useAsyncAction } from '../lib/useAsyncAction.js'
import { kvGet, kvSet } from '../lib/serverStore.js'
import PageShell from '../components/PageShell.jsx'
import Dialog from '../components/Dialog.jsx'

const STORAGE_KEY = 'smoke.smtp.form' // the form as it was left: stored with the workspace, so it is the same on another PC
// Profiles live on the Smoke backend (data folder), not in the browser. The password is never part of a profile.
const PROFILES_KEY = 'smoke.smtp.profiles'
const ACTIVE_KEY = 'smoke.smtp.active'
const uid = () => Math.random().toString(36).slice(2, 10)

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
  subject: 'Smoke SMTP test',
  body: 'This is a test message sent by Smoke.',
  htmlBody: false,
  timeoutSeconds: 20,
}

const kept = (value) => (value && typeof value === 'object' && !Array.isArray(value) ? value : {})

function load() {
  // The password is never persisted, and a value of the wrong shape (hand-edited store) is ignored rather than spread.
  return { ...defaults, ...kept(kvGet(STORAGE_KEY, null)), password: '' }
}

// Everything except the password, normalised against the defaults so profiles saved by an older version compare equal.
const settingsOf = (form) => {
  const { password, ...rest } = form
  return Object.fromEntries(Object.keys(defaults).filter((k) => k !== 'password').map((k) => [k, rest[k] ?? defaults[k]]))
}
const sameSettings = (a, b) => JSON.stringify(settingsOf(a)) === JSON.stringify(settingsOf(b))

// The report is for pasting into a ticket or mail: every step and reply, nothing secret (the password is never in a result).
function reportText(result) {
  const s = result.server
  const lines = [
    `${result.success ? 'SUCCESS' : 'FAILED'} — ${result.summary} (${result.durationMs} ms)`,
    result.diagnosis && `Diagnosis: ${result.diagnosis}`,
    s && `Server: ${s.host}:${s.port}${s.resolvedIp ? ` (${s.resolvedIp})` : ''}`,
    '',
    ...result.steps.flatMap((st) => [
      `${st.ok ? '[ok]  ' : '[FAIL]'} ${st.name}${st.code != null ? ` ${st.code}` : ''} (${st.durationMs} ms)`,
      ...(st.detail ? st.detail.split('\n').map((l) => `       ${l}`) : []),
    ]),
  ]
  const tls = s?.tls
  if (tls) lines.push('', `TLS: ${tls.protocol} · ${tls.cipher}`)
  if (tls?.certificate) {
    const c = tls.certificate
    lines.push(`Certificate: ${c.subject}`, `Issuer: ${c.issuer}`, `Valid: ${c.notBefore} → ${c.notAfter}`,
      `SAN: ${c.san.join(', ')}`, `Chain: ${c.chainStatus}`)
  }
  return lines.filter((l) => l !== null && l !== undefined && l !== false).join('\n')
}

const presets = [
  { label: 'STARTTLS 587', port: 587, security: 'starttls' },
  { label: 'SSL/TLS 465', port: 465, security: 'tls' },
  { label: 'Plain 25', port: 25, security: 'none' },
]

export default function Smtp() {
  const [profiles, setProfiles] = useState(() => kvGet(PROFILES_KEY, []))
  const [activeId, setActiveId] = useState(() => {
    const id = kvGet(ACTIVE_KEY, null)
    return kvGet(PROFILES_KEY, []).some((p) => p.id === id) ? id : null
  })
  const [form, setForm] = useState(() => {
    const p = kvGet(PROFILES_KEY, []).find((x) => x.id === kvGet(ACTIVE_KEY, null))
    return p ? { ...defaults, ...p.settings, password: '' } : load()
  })
  const [result, setResult] = useState(null)
  const [showPassword, setShowPassword] = useState(false)
  const [nameDialog, setNameDialog] = useState(null) // { mode: 'new' | 'rename', name }
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)

  const active = profiles.find((p) => p.id === activeId) || null
  const dirty = !!active && !sameSettings(form, { ...defaults, ...active.settings })

  const commitProfiles = (next) => { setProfiles(next); kvSet(PROFILES_KEY, next) }
  const chooseProfile = (id) => { setActiveId(id); kvSet(ACTIVE_KEY, id) }

  function selectProfile(id) {
    if (id === (activeId || '')) return
    if (dirty && !confirm(`Discard the unsaved changes to "${active.name}"?`)) return
    if (!id) return chooseProfile(null) // keep the current form as an unsaved one
    const p = profiles.find((x) => x.id === id)
    if (!p) return
    setForm({ ...defaults, ...p.settings, password: '' }) // the password is typed again for each profile
    setResult(null)
    setScan(null)
    chooseProfile(id)
  }

  function saveProfile() {
    if (!active) return setNameDialog({ mode: 'new', name: '' })
    commitProfiles(profiles.map((p) => (p.id === active.id ? { ...p, settings: settingsOf(form) } : p)))
    toast(`Saved "${active.name}"`, 'success')
  }

  function confirmName() {
    const name = nameDialog.name.trim()
    if (!name) return
    if (nameDialog.mode === 'rename') {
      commitProfiles(profiles.map((p) => (p.id === active.id ? { ...p, name } : p)))
    } else {
      const p = { id: uid(), name, settings: settingsOf(form) }
      commitProfiles([...profiles, p])
      chooseProfile(p.id)
    }
    setNameDialog(null)
  }

  function removeProfile() {
    if (!active || !confirm(`Delete the profile "${active.name}"? The form keeps its current values.`)) return
    commitProfiles(profiles.filter((p) => p.id !== active.id))
    chooseProfile(null)
  }

  const nameTaken = nameDialog && profiles.some((p) => p.name.toLowerCase() === nameDialog.name.trim().toLowerCase()
    && !(nameDialog.mode === 'rename' && p.id === activeId))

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

  // With a login that is an address, an empty From falls back to it: most servers only accept their own address.
  const fromAddress = form.from.trim() || (form.authenticate && form.username.includes('@') ? form.username.trim() : '')
  const valid = form.host.trim() && (!form.send || (fromAddress && form.to.trim()))
  const missing = !form.host.trim() ? 'Enter a host.'
    : form.send && !fromAddress ? 'Enter a From address.'
    : form.send && !form.to.trim() ? 'Enter a To address.'
    : form.authenticate && !form.username.trim() ? 'Enter a username.' : ''

  async function start() {
    if (!valid || busy) return
    const { password, ...persist } = form
    kvSet(STORAGE_KEY, persist)
    setResult(null)
    await run(
      () => smtpApi.test({ ...form, from: fromAddress, port: Number(form.port) || 25, timeoutSeconds: Number(form.timeoutSeconds) || 20 }),
      { onSuccess: setResult },
    )
  }

  const copyReport = () => navigator.clipboard.writeText(reportText(result))
    .then(() => toast('Report copied', 'success'), (e) => toast(`Copy failed: ${e.message}`, 'error'))

  return (
    <div onKeyDown={(e) => { if (e.key === 'Enter' && (e.ctrlKey || e.metaKey) && e.target.tagName !== 'BUTTON') { e.preventDefault(); start() } }}>
      <PageShell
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
            <button className="btn btn-primary" onClick={start} disabled={!valid || busy}
              title={missing || 'Run the test (Ctrl+Enter)'}>
              <Play /> {busy ? 'Testing…' : 'Run test'}
            </button>
          </>
        }
      >

      <div className="section">
        <h2 className="section-title">Profile</h2>
        <div className="flex gap-6 items-center wrap">
          <select className="input" style={{ minWidth: 240 }} value={activeId || ''} onChange={(e) => selectProfile(e.target.value)}>
            <option value="">{profiles.length ? '(no profile — unsaved settings)' : '(no profiles yet)'}</option>
            {[...profiles].sort((a, b) => a.name.localeCompare(b.name)).map((p) => (
              <option key={p.id} value={p.id}>{p.name}</option>
            ))}
          </select>
          <button className="btn btn-secondary btn-sm" onClick={saveProfile} disabled={!!active && !dirty}
            title={active ? 'Save the changes to this profile' : 'Save the current settings as a new profile'}>
            <Save /> {active ? 'Save' : 'Save as profile…'}
          </button>
          {active && (
            <>
              <button className="btn btn-secondary btn-sm" onClick={() => setNameDialog({ mode: 'new', name: `${active.name} copy` })}
                title="Save the current settings as a new profile"><Plus /> Save as new…</button>
              <button className="btn btn-ghost btn-sm btn-icon" title="Rename"
                onClick={() => setNameDialog({ mode: 'rename', name: active.name })}><Pencil /></button>
              <button className="btn btn-ghost btn-sm btn-icon btn-danger" title="Delete profile" onClick={removeProfile}><Trash2 /></button>
            </>
          )}
          {dirty && <span className="text-secondary">Unsaved changes</span>}
        </div>
        <div className="hint">Profiles keep everything except the password, which you type again for each test.</div>
      </div>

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
              <div className="flex gap-6 items-center">
                <input type={showPassword ? 'text' : 'password'} style={{ flex: 1 }} {...text('password')} autoComplete="new-password" />
                <button type="button" className="btn btn-ghost btn-sm btn-icon" onClick={() => setShowPassword((s) => !s)}
                  title={showPassword ? 'Hide password' : 'Show password'}>
                  {showPassword ? <EyeOff /> : <Eye />}
                </button>
              </div>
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
                <input {...text('from')} placeholder={form.authenticate && form.username.includes('@') ? form.username : 'me@example.com'} />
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
      {result && <Result result={result} onCopy={copyReport} />}

      {nameDialog && (
        <Dialog title={nameDialog.mode === 'rename' ? 'Rename profile' : 'New profile'} onClose={() => setNameDialog(null)}
          footer={<><button className="btn btn-secondary" onClick={() => setNameDialog(null)}>Cancel</button>
            <button className="btn btn-primary" onClick={confirmName} disabled={!nameDialog.name.trim() || nameTaken}>Save</button></>}>
          <div className="field">
            <label>Name</label>
            <input className="input" autoFocus value={nameDialog.name}
              onChange={(e) => setNameDialog({ ...nameDialog, name: e.target.value })}
              onKeyDown={(e) => { if (e.key === 'Enter' && nameDialog.name.trim() && !nameTaken) { e.stopPropagation(); confirmName() } }} />
            {nameTaken && <div className="hint">A profile with this name already exists.</div>}
          </div>
        </Dialog>
      )}
      </PageShell>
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

function Result({ result, onCopy }) {
  const { server } = result
  const tls = server?.tls
  const cert = tls?.certificate
  return (
    <div className="section">
      <h2 className="section-title flex gap-8 items-center">
        Result
        <button className="btn btn-ghost btn-sm" onClick={onCopy} title="Copy every step and reply as text"><Copy /> Copy report</button>
      </h2>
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
