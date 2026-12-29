import { useCallback, useEffect, useState } from 'react'
import { RefreshCw } from 'lucide-react'
import ErrorText from '../../components/ErrorText.jsx'
import Field from '../../components/Field.jsx'
import Panel from '../../components/Panel.jsx'
import { useToast } from '../../components/Toast.jsx'
import { gatewayApi } from '../../api.js'

// The image tab: the ai-imagegen service on the AI server - its own unit on its own port, so
// restarting it never interrupts chat - and the settings of the image model it runs. Applying
// edits the unit and restarts the service; the weights take about a minute to load afterwards.

// The presets the server knows. The page must say which ones carry a non-commercial license,
// so the note rides under the select with the chosen preset.
const MODELS = [
  { id: 'flux1-schnell', note: 'Fast distilled model. Commercial use is fine.' },
  { id: 'flux1-dev', note: 'Higher quality, slower. Non-commercial license.' },
  { id: 'qwen-image-2.1', note: 'Strong at text inside images. Non-commercial license.' },
]

// A service state as a coloured tag; anything not recognised stays dim rather than guessed.
const stateTag = (state) => {
  const tone = state === 'active' || state === 'running' ? 'gw-ok' : state === 'failed' ? 'gw-bad' : state ? 'gw-warn' : 'gw-dim'
  return <span className={`tag ${tone}`}>{state || 'unknown'}</span>
}

export default function GatewayImage() {
  const toast = useToast()
  const [info, setInfo] = useState(null)
  const [form, setForm] = useState(null)
  const [error, setError] = useState('')
  const [applyError, setApplyError] = useState('')
  const [busy, setBusy] = useState(false)
  const [result, setResult] = useState(null)

  const load = useCallback(async () => {
    setBusy(true)
    setError('')
    try {
      const r = await gatewayApi.imagegen()
      setInfo(r.info ?? null)
      // The form follows what the service runs, so reopening the tab shows the truth, not a guess.
      const s = r.info?.settings ?? {}
      setForm({
        modelId: s.modelId ?? '',
        backend: s.backend ?? 'cpu',
        steps: s.steps ?? '',
        cfg: s.cfg ?? '',
        width: s.width ?? '',
        height: s.height ?? '',
        threads: s.threads ?? '',
        gpuIndex: s.gpuIndex ?? '',
        maxVramGiB: s.maxVramGiB ?? '',
        memoryMaxGiB: s.memoryMaxGiB ?? '',
      })
    } catch (e) {
      setError(e.message)
    } finally {
      setBusy(false)
    }
  }, [])

  useEffect(() => { load() }, [load])

  const field = (key) => ({ value: form?.[key] ?? '', onChange: (e) => setForm({ ...form, [key]: e.target.value }) })

  // The server checks every number, so a rejected value comes back as its own message; the page
  // only asks that the shape be sent. After a taken change the service reports again, and the
  // form refills with what it now runs.
  const apply = async () => {
    setBusy(true)
    setApplyError('')
    setResult(null)
    try {
      const r = await gatewayApi.imagegenApply({
        modelId: form.modelId,
        backend: form.backend,
        steps: Number(form.steps),
        cfg: Number(form.cfg),
        width: Number(form.width),
        height: Number(form.height),
        threads: Number(form.threads),
        gpuIndex: Number(form.gpuIndex),
        maxVramGiB: Number(form.maxVramGiB),
        memoryMaxGiB: Number(form.memoryMaxGiB),
      })
      setResult(r.result ?? null)
      toast('Image settings applied', 'success')
      await load()
    } catch (e) {
      setApplyError(e.message)
    } finally {
      setBusy(false)
    }
  }

  const preset = MODELS.find((m) => m.id === form?.modelId)
  const models = info?.models ?? []

  return (
    <div className="board wide">
      <Panel title="Image service" info="ai-imagegen runs beside the chat engine on its own port, so restarting it never interrupts chat."
        actions={<button className="btn btn-secondary btn-sm" onClick={load} disabled={busy}><RefreshCw /> Refresh</button>}>
        <dl className="facts">
          <div><dt>Service</dt><dd>{stateTag(info?.service)}</dd></div>
          <div><dt>Model files</dt><dd>{models.length}</dd></div>
        </dl>
        {models.length > 0 ? (
          <div className="chips">
            {/* A chip that only shows what is on disk; clicking it does nothing. */}
            {models.map((m, i) => (
              <span key={typeof m === 'string' ? m : m.id ?? i} className="chip chip-static" title={typeof m === 'string' ? m : m.note ?? ''}>
                {typeof m === 'string' ? m : m.id ?? m.name ?? 'model'}
              </span>
            ))}
          </div>
        ) : <div className="text-secondary">No model files were listed.</div>}
        <ErrorText message={error} onRetry={load} />
      </Panel>

      <Panel title="Model settings" info="The unit is edited, checked and the service restarted; a rejected value comes back with the server's own message.">
        {form && (
          <>
            <div className="form-grid">
              <Field label="Model" note={preset?.note}>
                <select {...field('modelId')}>
                  {MODELS.map((m) => <option key={m.id} value={m.id}>{m.id}</option>)}
                </select>
              </Field>
              <Field label="Backend" hint="CPU is slower but needs no GPU; GPU needs a free card and fits the model in its memory.">
                <select {...field('backend')}>
                  <option value="cpu">cpu</option>
                  <option value="gpu">gpu</option>
                </select>
              </Field>
              <Field label="Steps"><input type="number" min="1" {...field('steps')} /></Field>
              <Field label="CFG" hint="How closely the picture follows the prompt."><input type="number" min="1" step="0.5" {...field('cfg')} /></Field>
              <Field label="Width"><input type="number" min="64" step="8" {...field('width')} /></Field>
              <Field label="Height"><input type="number" min="64" step="8" {...field('height')} /></Field>
              {/* Threads only mean something on the CPU backend; the GPU fields only on the GPU one. */}
              {form.backend === 'cpu' && <Field label="Threads" hint="CPU cores the image may use."><input type="number" min="1" {...field('threads')} /></Field>}
              {form.backend === 'gpu' && <Field label="GPU index" hint="Which card to use."><input type="number" min="0" {...field('gpuIndex')} /></Field>}
              {form.backend === 'gpu' && <Field label="Max VRAM (GiB)" hint="How much of the card's memory the model may take."><input type="number" min="0.5" step="0.5" {...field('maxVramGiB')} /></Field>}
              <Field label="Memory max (GiB)" hint="The ceiling for the whole run, weights included."><input type="number" min="0.5" step="0.5" {...field('memoryMaxGiB')} /></Field>
            </div>
            <ErrorText message={applyError} />
            <div className="input-row">
              <button className="btn btn-primary" onClick={apply} disabled={busy || !form.modelId}>Apply</button>
              <span className="hint">The image service restarts (about a minute while weights load); chat is unaffected.</span>
            </div>
            {result && (
              <div className="text-secondary">
                Applied — service {result.service ?? 'unknown'}{result.portUp ? ', port is up' : ', port is not up yet'}.
              </div>
            )}
          </>
        )}
        {!form && !error && <div className="text-secondary">Reading the image service…</div>}
      </Panel>
    </div>
  )
}
