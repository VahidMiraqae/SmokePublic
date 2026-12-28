import { homeLink, navGroups } from '../sections.js'
import { sectionKey } from '../lib/lanNav.js'

const GROUPS = [{ label: 'Start', links: [homeLink] }, ...navGroups]

// Turns sections on and off, in the groups of the menu. `only` holds the keys to offer; all when it is left out.
export default function SectionPicker({ isOn, onChange, disabled = false, only }) {
  return (
    <div className="section-picker">
      {GROUPS.map((group) => {
        const links = group.links.filter((l) => !only || only.has(sectionKey(l.to)))
        return links.length > 0 && (
          <div key={group.label} role="group" aria-label={group.label}>
            <div className="nav-group-title">{group.label}</div>
            <div className="chips">
              {links.map((link) => {
                const key = sectionKey(link.to)
                const Icon = link.icon
                return (
                  <button key={key} type="button" className="chip" aria-pressed={isOn(key)} disabled={disabled}
                    onClick={() => onChange(key, !isOn(key))}>
                    {Icon && <Icon />}{link.label}
                  </button>
                )
              })}
            </div>
          </div>
        )
      })}
    </div>
  )
}
