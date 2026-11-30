import { useEffect, useState } from 'react'
import { Folder, CornerLeftUp, X, Check } from 'lucide-react'
import { hosterApi } from '../api.js'

// Inline folder browser backed by the server-side filesystem endpoint
// (/api/hoster/fs). Navigates one directory level at a time and returns the
// chosen absolute path via onSelect.
export default function FolderBrowser({ initialPath, onSelect, onClose }) {
  const [listing, setListing] = useState(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState(null)

  async function load(path) {
    setLoading(true)
    setError(null)
    try {
      const data = await hosterApi.browse(path)
      setListing(data)
      if (data.error) setError(data.error)
    } catch (e) {
      setError(e.message)
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => {
    load(initialPath || undefined)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  const current = listing?.path || ''
  const canGoUp = !!listing && (!!listing.parent || !!listing.atDriveRoot)

  return (
    <div style={{ marginTop: 12 }}>
      <div className="flex gap-8 items-center mb-16">
        <button
          className="btn btn-secondary btn-icon"
          disabled={!canGoUp}
          onClick={() => load(listing.atDriveRoot ? undefined : listing.parent)}
          title="Up one level"
        >
          <CornerLeftUp />
        </button>
        <input readOnly value={current || '(drives)'} onFocus={(e) => e.target.select()} />
        <button className="btn btn-secondary btn-icon" onClick={onClose} title="Close"><X /></button>
      </div>

      {error && <div className="text-secondary" style={{ color: 'var(--danger)' }}>{error}</div>}

      <div className="folder-list">
        {loading && <div className="text-secondary" style={{ padding: 8 }}>Loading…</div>}
        {!loading && listing?.directories?.length === 0 && (
          <div className="text-secondary" style={{ padding: 8 }}>No sub-folders.</div>
        )}
        {!loading &&
          listing?.directories?.map((d) => (
            <button key={d.fullPath} className="folder-row" onClick={() => load(d.fullPath)}>
              <span className="folder-icon"><Folder /></span>
              <span>{d.name}</span>
            </button>
          ))}
      </div>

      <div className="flex-between mt-16">
        <span className="text-secondary">Choose a folder to set the path.</span>
        <button
          className="btn btn-primary btn-icon"
          disabled={!current}
          onClick={() => { onSelect(current); onClose() }}
          title="Use this folder"
        >
          <Check />
        </button>
      </div>
    </div>
  )
}
