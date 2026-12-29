import { Search, X } from 'lucide-react'

// The search box of a list. Esc or the x empties it. `label` is the placeholder and the accessible name.
export default function SearchField({ value, onChange, label = 'Search', className = '', autoFocus = false, inputRef }) {
  return (
    <div className={`search-field${className ? ` ${className}` : ''}`}>
      <Search aria-hidden="true" />
      <input ref={inputRef} value={value} placeholder={label} aria-label={label} spellCheck={false} autoFocus={autoFocus}
        onChange={(e) => onChange(e.target.value)}
        onKeyDown={(e) => { if (e.key === 'Escape' && value) { e.stopPropagation(); onChange('') } }} />
      {value && <button type="button" title="Clear" aria-label="Clear search" onClick={() => onChange('')}><X /></button>}
    </div>
  )
}
