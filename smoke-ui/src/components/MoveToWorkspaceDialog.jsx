import { useEffect, useState } from 'react'
import { workspacesApi } from '../api.js'
import Dialog from './Dialog.jsx'

// Put one item into another workspace on this PC. Copy leaves it here and puts a copy there; move also takes it out of
// this workspace, where it lands in that workspace's trash like any delete.
export default function MoveToWorkspaceDialog({ item, kind, move, onClose, onDone }) {
  const [spaces, setSpaces] = useState(null) // null: not loaded yet
  const [to, setTo] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let stale = false
    workspacesApi.list()
      .then((r) => {
        if (stale) return
        const others = (r.items ?? []).filter((w) => w.local && !w.active)
        setSpaces(others)
        if (others.length) setTo(others[0].id)
      })
      .catch((e) => { if (!stale) { setSpaces([]); setError(e.message) } })
    return () => { stale = true }
  }, [])

  async function go() {
    setBusy(true)
    try {
      const name = (spaces ?? []).find((w) => w.id === to)?.name
      onDone(await workspacesApi.transferItem(kind, item.id, to, move), name)
    } catch (e) {
      setError(e.message)
      setBusy(false)
    }
  }

  return (
    <Dialog
      title={move ? `Move "${item.title}" to a workspace` : `Copy "${item.title}" to a workspace`}
      onClose={onClose}
      footer={<>
        <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
        <button className="btn btn-primary" disabled={busy || !to} onClick={go}>
          {busy ? 'Working...' : (move ? 'Move it' : 'Copy it')}
        </button>
      </>}
    >
      <div className="field">
        <label htmlFor="move-dialog-workspace">Workspace</label>
        {spaces === null ? (
          <p className="hint">Loading the workspaces on this PC...</p>
        ) : spaces.length === 0 ? (
          <p className="hint">There is no other workspace on this PC yet. Make one under Settings first.</p>
        ) : (
          <select id="move-dialog-workspace" value={to} onChange={(e) => setTo(e.target.value)}>
            {spaces.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}
          </select>
        )}
      </div>

      <p className="hint">
        {move
          ? 'Moving takes it out of this workspace: it lands in this workspace\'s trash, so it can be put back.'
          : 'Copying leaves it here and puts a copy in the other workspace.'}
      </p>
      {error && <p className="text-danger">{error}</p>}
    </Dialog>
  )
}