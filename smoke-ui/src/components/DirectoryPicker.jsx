import { useState } from 'react'
import { FolderOpen, X } from 'lucide-react'
import FolderBrowser from './FolderBrowser.jsx'

// A folder path field. Type or paste an absolute path directly, or open the
// inline server-side browser to pick a folder.
export default function DirectoryPicker({ value, onChange, placeholder = 'Path', id, 'aria-describedby': describedBy }) {
  const [browsing, setBrowsing] = useState(false)

  return (
    <div>
      <div className="path-field">
        <input
          id={id}
          aria-describedby={describedBy}
          value={value || ''}
          onChange={(e) => onChange(e.target.value)}
          placeholder={placeholder}
          spellCheck={false}
          autoComplete="off"
        />
        <button
          className="btn btn-secondary btn-icon"
          onClick={() => setBrowsing((b) => !b)}
          title={browsing ? 'Close browser' : 'Browse folders'}
        >
          {browsing ? <X /> : <FolderOpen />}
        </button>
      </div>

      {browsing && (
        <FolderBrowser
          initialPath={value}
          onSelect={onChange}
          onClose={() => setBrowsing(false)}
        />
      )}
    </div>
  )
}
