import { useCallback, useEffect, useState } from 'react'
import { RefreshCw } from 'lucide-react'
import ErrorText from '../../components/ErrorText.jsx'
import Panel, { PanelRow } from '../../components/Panel.jsx'
import { useToast } from '../../components/Toast.jsx'
import { opencodeApi } from '../../api.js'

// The OpenCode tab: what OpenCode on this PC is configured with, its API key, the video and image
// tools it can drive, ffmpeg, and the real tests against the gateway. Everything here runs on this
// machine except the tests, which send requests to the AI server.

const TOOL_LABEL = { notInstalled: 'not installed', upToDate: 'up to date', different: 'different version' }
const TOOL_TONE = { notInstalled: 'gw-dim', upToDate: 'gw-ok', different: 'gw-warn' }
const TESTS = [
  { kind: 'server', label: 'Check server' },
  { kind: 'completion', label: 'Test completion' },
  { kind: 'video', label: 'Test video' },
  { kind: 'image', label: 'Test image' },
]

// A notes answer can be one string or a list; show it as one line either way.
const notesLine = (notes) => (Array.isArray(notes) ? notes.join(' · ') : notes ?? '')

export default function GatewayOpenCode() {
  const toast = useToast()
  const [state, setState] = useState(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  // The toggles start as null so they follow what the config says until the page touches them;
  // a later refresh (after a tools action, say) must not undo what was typed here.
  const [imageInput, setImageInput] = useState(null)
  const [setAsDefault, setSetAsDefault] = useState(null)
  const [applyError, setApplyError] = useState('')
  const [applyResult, setApplyResult] = useState(null)
  const [key, setKey] = useState('')
  const [keyError, setKeyError] = useState('')
  const [keyNote, setKeyNote] = useState(null)
  const [toolsError, setToolsError] = useState('')
  const [toolsNote, setToolsNote] = useState(null)
  const [ffmpegError, setFfmpegError] = useState('')
  const [ffmpegNote, setFfmpegNote] = useState(null)
  const [testing, setTesting] = useState(null)
  const [testError, setTestError] = useState('')
  const [testResult, setTestResult] = useState(null)

  const load = useCallback(async () => {
    setBusy(true)
    setError('')
    try {
      setState(await opencodeApi.state())
    } catch (e) {
      setError(e.message)
    } finally {
      setBusy(false)
    }
  }, [])

  useEffect(() => { load() }, [load])

  const run = async (setError, action) => {
    setBusy(true)
    setError('')
    try { await action() } catch (e) { setError(e.message) } finally { setBusy(false) }
  }

  const apply = () => run(setApplyError, async () => {
    const r = await opencodeApi.apply({
      imageInput: imageInput ?? Boolean(state?.config?.imageInputEnabled),
      setAsDefault: setAsDefault ?? Boolean(state?.config?.isDefaultModel),
    })
    setApplyResult(r)
    toast('Config applied', 'success')
    await load()
  })

  // The key is stored as the LOCAL_CODEX_API_KEY user environment variable for OpenCode. It is
  // never echoed back: the field is cleared the moment the save is taken.
  const saveKey = () => run(setKeyError, async () => {
    const r = await opencodeApi.setKey(key)
    if (!r.ok) throw new Error(r.note ?? 'The key was not saved.')
    setKey('')
    setState((s) => ({ ...s, keySet: true }))
    setKeyNote(r.note ?? 'Key saved.')
    toast('Key saved', 'success')
  })

  const toolAction = (tool, action) => run(setToolsError, async () => {
    const r = await opencodeApi.tools({ tool, action })
    setToolsNote(`${tool === 'video' ? 'Video' : 'Image'} tool ${action === 'install' ? 'installed' : 'removed'}${notesLine(r.notes) ? `: ${notesLine(r.notes)}` : ''}.`)
    toast(action === 'install' ? 'Tool installed' : 'Tool removed', 'success')
    await load()
  })

  const installFfmpeg = () => run(setFfmpegError, async () => {
    const r = await opencodeApi.ffmpegInstall()
    if (r.exitCode !== 0) throw new Error(`winget exited with code ${r.exitCode}${r.path ? ` (${r.path})` : ''}.`)
    setFfmpegNote(`Installed to ${r.path}.`)
    toast('ffmpeg installed', 'success')
    await load()
  })

  const test = (kind) => run(setTestError, async () => {
    setTesting(kind)
    setTestResult(null)
    try {
      const r = await opencodeApi.test(kind)
      setTestResult({ kind, ok: Boolean(r.ok), message: r.message })
    } finally {
      setTesting(null)
    }
  })

  const config = state?.config
  const ffmpegPath = state?.ffmpeg?.path ?? (typeof state?.ffmpeg === 'string' ? state.ffmpeg : null)
  const imageInputOn = imageInput ?? Boolean(config?.imageInputEnabled)
  const defaultOn = setAsDefault ?? Boolean(config?.isDefaultModel)

  return (
    <div className="board wide">
      <Panel title="Config" info="The OpenCode config file on this PC. Applying writes it after a backup; the previous copy is kept."
        actions={<button className="btn btn-secondary btn-sm" onClick={load} disabled={busy}><RefreshCw /> Refresh</button>}>
        {config?.error && <div className="text-secondary gw-warn">The last read could not use the file: {config.error}</div>}
        {state ? (
          <>
            <dl className="facts">
              <div><dt>File</dt><dd>{config?.fileExists ? <span className="gw-ok">exists</span> : <span className="gw-warn">missing</span>}</dd></div>
              <div><dt>Provider</dt><dd>{config?.providerPresent ? <span className="gw-ok">present</span> : <span className="gw-warn">missing</span>}</dd></div>
              <div><dt>Default model</dt><dd>{config?.isDefaultModel ? 'yes' : 'no'}</dd></div>
              <div><dt>Image input</dt><dd>{config?.imageInputEnabled ? 'on' : 'off'}</dd></div>
              <div><dt>Base URL</dt><dd className="mono">{config?.baseUrl || '—'}</dd></div>
              <div><dt>API key</dt><dd className="mono">{config?.apiKeyReference || '—'}</dd></div>
            </dl>
            {state.configPath && <div className="hint mono">{state.configPath}</div>}
            <div className="form-checks">
              <label><input type="checkbox" checked={imageInputOn} disabled={busy} onChange={(e) => setImageInput(e.target.checked)} /> Enable image input</label>
              <label><input type="checkbox" checked={defaultOn} disabled={busy} onChange={(e) => setSetAsDefault(e.target.checked)} /> Set as the default model</label>
            </div>
            <div className="flex gap-6">
              <button className="btn btn-primary btn-sm" onClick={apply} disabled={busy}>Apply config</button>
            </div>
          </>
        ) : !error && <div className="text-secondary">Reading the config…</div>}
        {applyResult && (
          <div className="text-secondary">
            {notesLine(applyResult.notes)}
            {applyResult.backup && <> Backup: <span className="mono">{applyResult.backup}</span></>}
          </div>
        )}
        <ErrorText message={applyError} />
      </Panel>

      <Panel title="API key" info="The key OpenCode sends to the gateway. It is stored as the LOCAL_CODEX_API_KEY user environment variable on this PC and is never shown again.">
        <div className="text-secondary">{!state ? (!error && 'Reading…') : state.keySet ? 'A key is set.' : 'No key set yet.'}</div>
        <span className="input-row">
          <input type="password" className="grow" autoComplete="off" spellCheck={false} placeholder="API key" value={key} disabled={busy}
            onChange={(e) => setKey(e.target.value)} />
          <button className="btn btn-secondary btn-sm" onClick={saveKey} disabled={busy || !key.trim()}>Save key</button>
        </span>
        {keyNote && <div className="text-secondary">{keyNote}</div>}
        <ErrorText message={keyError} />
      </Panel>

      <Panel title="Tools" info="The video and image tools OpenCode can drive. Installing downloads them onto this PC; removing takes them off."
        actions={state?.toolDir ? <span className="hint mono">{state.toolDir}</span> : undefined}>
        {state ? (
          ['video', 'image'].map((tool) => {
            const toolState = state.tools?.[tool]
            return (
              <PanelRow key={tool} label={tool === 'video' ? 'Video' : 'Image'}>
                <span className="input-row">
                  <span className={`tag ${TOOL_TONE[toolState] ?? 'gw-dim'}`}>{TOOL_LABEL[toolState] ?? 'unknown'}</span>
                  <button className="btn btn-secondary btn-sm" disabled={busy || toolState === 'upToDate'} onClick={() => toolAction(tool, 'install')}>Install</button>
                  <button className="btn btn-ghost btn-sm btn-danger" disabled={busy || !toolState || toolState === 'notInstalled'} onClick={() => toolAction(tool, 'remove')}>Remove</button>
                </span>
              </PanelRow>
            )
          })
        ) : !error && <div className="text-secondary">Reading the tools…</div>}
        {toolsNote && <div className="text-secondary">{toolsNote}</div>}
        <ErrorText message={toolsError} />
      </Panel>

      <Panel title="ffmpeg" info="Needed by the video tool. Installing runs winget, which can take a minute.">
        {!state ? (!error && <div className="text-secondary">Reading…</div>)
          : ffmpegPath
            ? <div className="text-secondary">Found at <span className="mono gw-path">{ffmpegPath}</span>.</div>
            : <>
              <div className="text-secondary">Not found on this PC.</div>
              <button className="btn btn-secondary btn-sm" onClick={installFfmpeg} disabled={busy}>Install ffmpeg</button>
            </>}
        {ffmpegNote && <div className="text-secondary">{ffmpegNote}</div>}
        <ErrorText message={ffmpegError} />
      </Panel>

      <Panel title="Tests" info="Each test sends a real request to the gateway: a completion takes a model slot, and the video and image tests generate content. Check server only asks whether the gateway is up.">
        <div className="flex gap-6">
          {TESTS.map((t) => (
            <button key={t.kind} className="btn btn-secondary btn-sm" disabled={busy || testing === t.kind} onClick={() => test(t.kind)}>
              {testing === t.kind ? 'Running…' : t.label}
            </button>
          ))}
        </div>
        {testResult && (
          <div className={`hint ${testResult.ok ? 'gw-ok' : 'gw-bad'}`}>
            {TESTS.find((t) => t.kind === testResult.kind)?.label}: {testResult.message}
          </div>
        )}
        <ErrorText message={testError} />
      </Panel>
    </div>
  )
}
