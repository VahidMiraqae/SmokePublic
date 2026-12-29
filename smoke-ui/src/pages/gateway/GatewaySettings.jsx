import { useState } from 'react'
import { KeyRound } from 'lucide-react'
import ErrorText from '../../components/ErrorText.jsx'
import Field from '../../components/Field.jsx'
import Panel from '../../components/Panel.jsx'
import { useToast } from '../../components/Toast.jsx'
import { gatewayApi } from '../../api.js'

const SERVER_FIELDS = ['host', 'port', 'trafficMinutes', 'script']

// Which server is read, and what this PC signs in with. Two accounts live here: the one that
// watches (reads the snapshot, never changes anything) and the one that may change settings on
// the server. Both keep their password in Smoke's Vault, never in the settings file.
export default function GatewaySettings({ settings, signIn, opsSignIn, busy, setBusy, onSaved, onConnected, onOpsConnected }) {
  const toast = useToast()
  const [form, setForm] = useState(settings)
  const [entry, setEntry] = useState(settings.vaultEntry ?? '')
  const [account, setAccount] = useState(settings.user ?? '')
  const [password, setPassword] = useState('')
  const [opsAccount, setOpsAccount] = useState(settings.opsUser ?? 'aiops')
  const [opsEntry, setOpsEntry] = useState(settings.opsVaultEntry ?? 'AI gateway ops')
  const [opsPassword, setOpsPassword] = useState('')
  const [serverError, setServerError] = useState('')
  const [signInError, setSignInError] = useState('')
  const [opsError, setOpsError] = useState('')
  const field = (key) => ({ value: form[key] ?? '', onChange: (e) => setForm({ ...form, [key]: e.target.value }) })
  const changed = SERVER_FIELDS.some((k) => String(form[k] ?? '') !== String(settings[k] ?? ''))

  const run = async (setError, action) => {
    setBusy(true)
    setError('')
    try { await action() } catch (e) { setError(e.message) } finally { setBusy(false) }
  }

  const save = () => run(setServerError, async () => {
    const r = await gatewayApi.saveSettings({
      ...settings,
      host: form.host.trim(), script: form.script,
      port: Number(form.port) || 22,
      trafficMinutes: Number(form.trafficMinutes) || 20,
    })
    onSaved(r)
    setForm(r.settings)
    toast('Saved', 'success')
  })

  // One press: the account and its password go to Smoke's Vault, and the answer is one real
  // read, so the page knows on the spot whether this PC can now see the gateway.
  const signInWith = (request) => run(setSignInError, async () => {
    const r = await gatewayApi.connect(request)
    onConnected(r)
    setEntry(r.settings.vaultEntry ?? '')
    setAccount(r.signIn?.user ?? r.settings.user ?? '')
    setPassword('')
    if (!r.ok) throw new Error(r.error)
    toast('Connected', 'success')
  })

  const signedIn = signIn?.via === 'vault' ? `Signs in as ${signIn.user} with the password in the Vault.`
    : signIn?.via === 'keys' ? `Signs in as ${signIn.user} with the keys in your .ssh folder.`
      : 'Nothing to sign in with yet.'

  // One press: the settings account and its password go to the Vault, and the answer says which
  // account this PC will use for the writes on the Strata, Image and Admission tabs.
  const connectOps = () => run(setOpsError, async () => {
    const r = await gatewayApi.connectSettings({ entry: opsEntry, user: opsAccount, password: opsPassword })
    onOpsConnected(r)
    setOpsAccount(r.signInSettings?.user ?? opsAccount)
    setOpsPassword('')
    if (!r.ok) throw new Error(r.error)
    toast('Settings account connected', 'success')
  })

  const opsSignedIn = opsSignIn?.via === 'vault' ? `Signs in as ${opsSignIn.user} with the password in the Vault.`
    : opsSignIn?.via === 'keys' ? `Signs in as ${opsSignIn.user} with the keys in your .ssh folder.`
      : 'Nothing to sign in with yet.'

  return (
    <div className="board wide">
      <Panel title="Server" actions={<button className="btn btn-primary btn-sm" onClick={save} disabled={busy || !changed || !form.host?.trim()}>Save</button>}>
        <div className="form-grid">
          <Field label="Host"><input spellCheck={false} {...field('host')} /></Field>
          <Field label="SSH port"><input type="number" min="1" max="65535" {...field('port')} /></Field>
          <Field label="Traffic window (minutes)" hint="How far back the requests of each client are counted."><input type="number" min="1" max="720" {...field('trafficMinutes')} /></Field>
        </div>
        <Field label="Snapshot command"
          hint="One command that prints one JSON with everything this page shows. The gateway listens only on the server itself, so it is read this way. It reads metrics, logs, sockets and the GPU state, and sends no request to the model.">
          <input className="mono" spellCheck={false} {...field('script')} />
        </Field>
        <ErrorText message={serverError} />
      </Panel>

      <Panel title="Sign in">
        <div className="text-secondary">{signedIn}</div>
        <div className="form-grid">
          <Field label="Account"
            hint="Use an account on the server that may only run the snapshot command — it watches and changes nothing. Its password then opens nothing else.">
            <input autoComplete="off" spellCheck={false} value={account} onChange={(e) => setAccount(e.target.value)} />
          </Field>
          <Field label="Vault entry" hint="The name the password is kept under in Smoke's Vault. The gateway settings never hold the password.">
            <input spellCheck={false} value={entry} onChange={(e) => setEntry(e.target.value)} />
          </Field>
        </div>
        <Field label="Password" hint="Type it once on each PC that watches the gateway. Leave it empty to keep the one that is stored.">
          <input type="password" autoComplete="off" value={password} placeholder={signIn?.via === 'vault' ? 'Stored' : ''}
            onChange={(e) => setPassword(e.target.value)} />
        </Field>
        <ErrorText message={signInError} />
        <div className="flex gap-6">
          <button className="btn btn-secondary" onClick={() => signInWith({ entry, user: account, password })} disabled={busy || !account.trim()}><KeyRound /> Connect</button>
          {/* No Vault entry: the keys in .ssh, the way the terminal does it. An empty account asks for the one those keys belong to. */}
          <button className="btn btn-ghost" onClick={() => signInWith({ entry: '', user: '', password: null })} disabled={busy}>Use my .ssh keys</button>
        </div>
      </Panel>

      <Panel title="Settings account">
        <div className="text-secondary">{opsSignedIn}</div>
        <div className="form-grid">
          <Field label="Account"
            hint="An account on the server that may change settings: admission, the engine flags, the image unit. Use an account whose password opens nothing else.">
            <input autoComplete="off" spellCheck={false} value={opsAccount} onChange={(e) => setOpsAccount(e.target.value)} />
          </Field>
          <Field label="Vault entry" hint="The name the password is kept under in Smoke's Vault, apart from the watching account's entry.">
            <input spellCheck={false} value={opsEntry} onChange={(e) => setOpsEntry(e.target.value)} />
          </Field>
        </div>
        <Field label="Password" hint="Type it once on each PC that changes settings. Leave it empty to keep the one that is stored.">
          <input type="password" autoComplete="off" value={opsPassword} placeholder={opsSignIn?.via === 'vault' ? 'Stored' : ''}
            onChange={(e) => setOpsPassword(e.target.value)} />
        </Field>
        <ErrorText message={opsError} />
        <div className="flex gap-6">
          <button className="btn btn-secondary" onClick={connectOps} disabled={busy || !opsAccount.trim()}><KeyRound /> Connect</button>
        </div>
        <div className="hint">This account only changes settings on the server — who is admitted, the engine flags, the image unit.
          The watching account stays read-only. The password goes to Smoke's Vault; it is never written into the settings file.</div>
      </Panel>
    </div>
  )
}
