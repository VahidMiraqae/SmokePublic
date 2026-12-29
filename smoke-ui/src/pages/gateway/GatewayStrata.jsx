import { useCallback, useEffect, useState } from 'react'
import { RefreshCw } from 'lucide-react'
import ErrorText from '../../components/ErrorText.jsx'
import Panel, { PanelRow } from '../../components/Panel.jsx'
import { gatewayApi } from '../../api.js'

// The engine tab: the flags on the strata launch line, and the restart that loads them. Setting a
// flag only edits the wrapper on the server, which checks the value and keeps a backup; nothing
// takes effect until the engine restarts, and the restart is never automatic - it takes two
// presses here, because chat is down while the model loads.

// The flags and what the server accepts for each. `options` draws a select; without it the field
// takes typed text and checks the same rule the server checks, so the Set button only lights up
// for a value that would be taken. The context rule also allows a bare number of tokens, so it
// stays a text field with the presets offered as suggestions.
const FLAGS = [
  { key: 'context', label: 'Context', hint: 'How much context the engine keeps per request: 32k, 64k, 128k or 256k, or a number of tokens (up to 7 digits).',
    suggest: ['32k', '64k', '128k', '256k'], placeholder: '32k, 64k, 128k, 256k or a number',
    ok: (v) => /^(32k|64k|128k|256k|\d{1,7})$/i.test(v) },
  { key: 'parallel', label: 'Parallel', hint: 'How many requests the engine serves at the same time, 1 to 32.',
    placeholder: '1–32', ok: (v) => /^\d+$/.test(v) && Number(v) >= 1 && Number(v) <= 32 },
  { key: 'kv', label: 'KV cache', hint: 'How the key/value cache is stored.',
    options: ['int8', 'q4_0', 'k8v4', 'fp16'], ok: (v) => ['int8', 'q4_0', 'k8v4', 'fp16'].includes(v) },
  { key: 'vision', label: 'Vision', hint: 'Whether the engine accepts images, and where they are processed.',
    options: ['off', 'on', 'gpu', 'cpu'], ok: (v) => ['off', 'on', 'gpu', 'cpu'].includes(v) },
  { key: 'thinking', label: 'Thinking', hint: 'Whether the engine reasons before it answers.',
    options: ['on', 'off'], ok: (v) => ['on', 'off'].includes(v) },
  { key: 'kvResident', serverKey: 'kv-resident', label: 'KV resident', hint: 'How many KV blocks stay resident in memory, 1 to 1048576.',
    placeholder: '1–1048576', ok: (v) => /^\d+$/.test(v) && Number(v) >= 1 && Number(v) <= 1048576 },
  { key: 'gpu', label: 'GPU', hint: 'The GPU indices the engine may use, as digits and commas, like "0,1".',
    placeholder: '0,1', ok: (v) => /^\d+(,\d+)*$/.test(v) },
]

// A service or engine state as a coloured tag; anything not recognised stays dim rather than guessed.
const stateTag = (state) => {
  const tone = state === 'active' || state === 'running' ? 'gw-ok'
    : state === 'failed' ? 'gw-bad'
    : state === 'idle' || !state ? 'gw-dim' : 'gw-warn'
  return <span className={`tag ${tone}`}>{state || 'unknown'}</span>
}
const yesNo = (v) => (v == null ? '—' : v ? 'yes' : 'no')
// Elapsed time in the shape a person reads while waiting for a model to load.
const since = (ms) => {
  const s = Math.max(0, Math.round(ms / 1000))
  return s >= 60 ? `${Math.floor(s / 60)} min ${s % 60} s` : `${s} s`
}

export default function GatewayStrata() {
  const [info, setInfo] = useState(null)
  const [status, setStatus] = useState(null)
  const [error, setError] = useState('')
  const [flagError, setFlagError] = useState('')
  const [busy, setBusy] = useState(false)
  const [typed, setTyped] = useState({})
  const [note, setNote] = useState(null)
  const [armed, setArmed] = useState(false)
  const [restarting, setRestarting] = useState(false)
  const [restartAt, setRestartAt] = useState(null)
  const [restartNote, setRestartNote] = useState(null)
  const [restartError, setRestartError] = useState('')

  const flags = info?.flags ?? null

  const load = useCallback(async () => {
    setBusy(true)
    setError('')
    try {
      const [s, st] = await Promise.all([gatewayApi.strata(), gatewayApi.strataStatus()])
      setInfo(s.info ?? null)
      setStatus(st.status ?? null)
    } catch (e) {
      setError(e.message)
    } finally {
      setBusy(false)
    }
  }, [])

  useEffect(() => { load() }, [load])

  // After a restart the engine loads the model, which can take minutes. The old engine keeps
  // reporting loaded until it stops, so "back" needs the page to have seen the service leave
  // "active" (or the engine drop loaded) at least once, and then loaded again. Failure is the
  // service reaching failed/inactive; 25 minutes is the honest timeout - the unit allows 1200 s
  // to start, and a slow cold prefill can delay /v1/status well beyond that.
  const [sawDown, setSawDown] = useState(false)
  useEffect(() => {
    if (!restarting) return
    const started = Date.now()
    const timer = setInterval(async () => {
      if (Date.now() - started > 25 * 60 * 1000) {
        clearInterval(timer)
        setRestarting(false)
        setRestartNote('Still not back after 25 minutes. The service may have failed to start - check it on the server.')
        return
      }
      try {
        const st = await gatewayApi.strataStatus()
        const s = st.status ?? null
        setStatus(s)
        const service = s?.service
        if (service === 'failed' || service === 'inactive') {
          clearInterval(timer)
          setRestarting(false)
          setRestartNote(`The service is ${service}; the engine did not come back with the new flags.`)
        } else if (service !== 'active' || !s?.loaded) {
          setSawDown(true)
        } else if (sawDown) {
          clearInterval(timer)
          setRestarting(false)
          setRestartNote('The engine is back and the model is loaded.')
        }
      } catch (e) {
        clearInterval(timer)
        setRestarting(false)
        setRestartError(e.message)
      }
    }, 5000)
    return () => clearInterval(timer)
  }, [restarting, sawDown])

  const setFlag = async (flag, value) => {
    setBusy(true)
    setFlagError('')
    setNote(null)
    try {
      const r = await gatewayApi.strataSet({ key: flag.serverKey ?? flag.key, value })
      // The answer carries the whole flag map, so the table shows what the server now holds.
      setInfo((i) => ({ ...i, flags: r.flags ?? { ...i.flags, [flag.key]: value } }))
      setTyped((t) => ({ ...t, [flag.key]: '' }))
      setNote(r.note ?? `${flag.label} set.`)
    } catch (e) {
      setFlagError(e.message)
    } finally {
      setBusy(false)
    }
  }

  // Two presses on purpose: the first only arms the confirm, the second fires. Never automatic.
  const restart = async () => {
    if (!armed) {
      setArmed(true)
      return
    }
    setArmed(false)
    setRestartError('')
    setSawDown(false)
    try {
      const r = await gatewayApi.strataRestart()
      setRestartAt(Date.now())
      setRestartNote(r.note ?? 'Restarting — the model is loading.')
      setRestarting(true)
    } catch (e) {
      setRestartError(e.message)
    }
  }

  const control = (flag) => {
    const value = typed[flag.key] ?? ''
    if (flag.options) {
      // A value the server holds but the list does not know is offered too, so the select never lies.
      const current = flags?.[flag.key]
      const options = current && !flag.options.includes(current) ? [current, ...flag.options] : flag.options
      return (
        <select value={value} disabled={busy} onChange={(e) => setTyped({ ...typed, [flag.key]: e.target.value })}>
          <option value="">—</option>
          {options.map((o) => <option key={o} value={o}>{o}</option>)}
        </select>
      )
    }
    return (
      <input className="mono" spellCheck={false} placeholder={flag.placeholder} value={value} disabled={busy}
        list={flag.suggest ? 'gw-strata-context' : undefined}
        onChange={(e) => setTyped({ ...typed, [flag.key]: e.target.value.trim() })} />
    )
  }

  return (
    <div className="board wide">
      <Panel title="Engine" info="The strata service on the AI server, and what the engine reports right now."
        actions={<button className="btn btn-secondary btn-sm" onClick={load} disabled={busy}><RefreshCw /> Refresh</button>}>
        <dl className="facts">
          <div><dt>Service</dt><dd>{stateTag(info?.service ?? status?.service)}</dd></div>
          <div><dt>State</dt><dd>{stateTag(status?.state)}</dd></div>
          <div><dt>Model loaded</dt><dd>{yesNo(status?.loaded)}</dd></div>
          <div><dt>Running</dt><dd>{yesNo(status?.running)}</dd></div>
          <div><dt>Busy slots</dt><dd>{status?.busySlots ?? '—'}</dd></div>
        </dl>
        <ErrorText message={error} onRetry={load} />
      </Panel>

      <Panel title="Engine flags"
        info="Each flag is one option on the engine's launch line. Setting writes it on the server, which checks the value and keeps a backup. Nothing changes until the engine restarts - that is a separate press below.">
        {FLAGS.map((flag) => (
          <PanelRow key={flag.key} label={flag.label} info={flag.hint}>
            <span className="input-row">
              <span className="hint mono gw-dim" title="Current value">{flags?.[flag.key] ?? '—'}</span>
              {control(flag)}
              <button className="btn btn-secondary btn-sm" disabled={busy || !flag.ok(typed[flag.key] ?? '')}
                onClick={() => setFlag(flag, typed[flag.key])}>Set</button>
            </span>
          </PanelRow>
        ))}
        {/* The context field offers the presets as suggestions; the datalist is one for all rows. */}
        <datalist id="gw-strata-context">{(FLAGS.find((f) => f.suggest)?.suggest ?? []).map((s) => <option key={s} value={s} />)}</datalist>
        {note && <div className="text-secondary">{note}</div>}
        <ErrorText message={flagError} />
      </Panel>

      <Panel title="Restart the engine"
        info="Restarting loads the flags above into a fresh engine. Chat is down while the model loads - that can take minutes. Nothing restarts on its own: it takes two presses here.">
        {restarting ? (
          <div className="hint">
            Loading the model{restartAt ? ` — ${since(Date.now() - restartAt)} elapsed` : ''}. Chat is down until the engine reports loaded; this page checks every 5 seconds.
          </div>
        ) : (
          <button className={armed ? 'btn btn-danger' : 'btn btn-secondary'} onClick={restart} disabled={busy}>
            {armed ? 'Confirm — chat goes down while the model loads' : 'Restart engine'}
          </button>
        )}
        {restartNote && <div className="text-secondary">{restartNote}</div>}
        <ErrorText message={restartError} />
      </Panel>
    </div>
  )
}
