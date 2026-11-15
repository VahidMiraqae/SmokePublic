import { NavLink } from 'react-router-dom'
import { chapters } from '../data/chapters.js'

export default function ChapterTabs() {
  return (
    <div className="tab-list">
      {chapters.map((ch) => (
        <NavLink
          key={ch.id}
          to={`/meriam/ch/${ch.id}`}
          className={({ isActive }) => 'mer-tab' + (isActive ? ' active' : '')}
        >
          <span className="tab-num">Ch {ch.number}</span>
          <span className="tab-title">{ch.title}</span>
        </NavLink>
      ))}
    </div>
  )
}
