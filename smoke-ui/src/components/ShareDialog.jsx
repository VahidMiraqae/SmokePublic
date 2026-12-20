import { useEffect, useState } from 'react'
import { Send } from 'lucide-react'
import { shareItApi } from '../api.js'
import { SHARE_MODES } from '../lib/itemActions.js'
import Dialog from './Dialog.jsx'

// Share one item with a member on the LAN, and choose what they may do with the copy: read it, or change it as their
// own. The offer waits for their answer; nothing is added to their PC until they agree.
export default function ShareDialog({ item, module, onClose, onSent }) {
  const [members, setMembers] = useState(null) // null: not loaded yet
  const [peerId, setPeerId] = useState('')
  const [mode, setMode] = useState('editable')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let stale = false
    shareItApi.state()
      .then((r) => { if (!stale) setMembers(r.members ?? []) })
      .catch((e) => { if (!stale) { setMembers([]); setError(e.message) } })
    return () => { stale = true }
  }, [])

  async function send() {
    setBusy(true)
    try {
      onSent(await shareItApi.send(peerId, module, item.id, mode))
    } catch (e) {
      setError(e.message)
      setBusy(false)
    }
  }

  return (
    <Dialog
      title={`Share "${item.title}"`}
      onClose={onClose}
      footer={<>
        <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
        <button className="btn btn-primary" disabled={busy || !peerId} onClick={send}>
          <Send /> {busy ? 'Sending...' : 'Send the offer'}
        </button>
      </>}
    >
      <div className="field">
        <label htmlFor="share-dialog-peer">Share with</label>
        {members === null ? (
          <p className="hint">Asking which members are on this network...</p>
        ) : members.length === 0 ? (
          <p className="hint">No Smoke member is online right now.</p>
        ) : (
          <select id="share-dialog-peer" value={peerId} onChange={(e) => setPeerId(e.target.value)}>
            <option value="">Choose a member</option>
            {members.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
        )}
      </div>

      <div className="field">
        <label>What they may do with it</label>
        {SHARE_MODES.map((m) => (
          <label key={m.id} className="flex gap-6 items-center" style={{ marginBottom: 6 }}>
            <input type="radio" name="share-dialog-mode" value={m.id}
              checked={mode === m.id} onChange={() => setMode(m.id)} />
            <span><strong>{m.label}</strong> <span className="text-secondary">{m.hint}</span></span>
          </label>
        ))}
      </div>

      <p className="hint">They decide: the copy is only added to their PC once they agree.</p>
      {error && <p className="text-danger">{error}</p>}
    </Dialog>
  )
}