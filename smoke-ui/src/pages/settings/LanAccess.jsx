import { useState } from 'react'
import Panel from '../../components/Panel.jsx'
import SectionPicker from '../../components/SectionPicker.jsx'
import PagePending from '../../components/PagePending.jsx'
import { useToast } from '../../components/Toast.jsx'
import { useResource } from '../../lib/useResource.js'
import { useAsyncAction } from '../../lib/useAsyncAction.js'
import { lanApi } from '../../api.js'


// The server says which sections can be shared; it refuses a list with any other in it.
const read = (r) => ({ sharable: new Set(r.sections), saved: new Set(r.allowed) })

// Which sections other PCs may see. A click only marks a section; nothing is shared before Save.
export default function LanAccess() {
  const toast = useToast()
  const { busy, run } = useAsyncAction(toast)
  const { data, setData, error, reload } = useResource(() => lanApi.get().then(read))
  const [draft, setDraft] = useState(null) // null until something is changed

  if (!data) return <PagePending title="Settings" label="LAN access" error={error} onRetry={reload} />

  const { saved, sharable } = data
  const on = draft ?? saved
  const changes = [...new Set([...on, ...saved])].filter((key) => on.has(key) !== saved.has(key)).length
  const change = (key, value) => {
    const next = new Set(on)
    if (value) next.add(key)
    else next.delete(key)
    setDraft(next)
  }
  const save = () => run(async () => {
    setData(read(await lanApi.save([...on])))
    setDraft(null)
    toast('LAN access saved.')
  })

  return (
    <Panel title="Shared on this network"
      info="Other PCs on the network can open this PC's address on port 5253 and see the marked sections, read-only. No token is needed."
      actions={
        <>
          {changes > 0 && <button className="btn btn-ghost btn-sm" disabled={busy} onClick={() => setDraft(null)}>Undo</button>}
          <button className="btn btn-primary btn-sm" disabled={busy || changes === 0} onClick={save}>
            {changes > 0 ? `Save ${changes} change${changes === 1 ? '' : 's'}` : 'Saved'}
          </button>
        </>
      }>
      <SectionPicker isOn={(key) => on.has(key)} onChange={change} disabled={busy} only={sharable} />
    </Panel>
  )
}
