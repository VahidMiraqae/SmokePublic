import { NavLink } from 'react-router-dom'
import { useMeriam } from '../context.js'

export default function ChapterTabs() {
  const { base, chapters } = useMeriam()
  return (
    <div className="tab-list">
      {chapters.map((ch) => (
        <NavLink
          key={ch.id}
          to={`${base}/ch/${ch.id}`}
          className={({ isActive }) => 'mer-tab' + (isActive ? ' active' : '')}
        >
          <span className="tab-num">Ch {ch.number}</span>
          <span className="tab-title">{ch.title}</span>
        </NavLink>
      ))}
    </div>
  )
}
