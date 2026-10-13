import { NavLink, Outlet } from 'react-router-dom'
import { sections } from '../sections.js'

export default function Layout() {
  return (
    <div className="app">
      <aside className="sidebar">
        <div className="brand">AShort</div>
        <nav>
          {sections.map((section) => (
            <div key={section.id}>
              <div className="nav-group-title">{section.title}</div>
              {section.links.map((link) => (
                <NavLink key={link.to} to={link.to} end={link.end}>{link.label}</NavLink>
              ))}
            </div>
          ))}
        </nav>
      </aside>
      <main className="content">
        <Outlet />
      </main>
    </div>
  )
}
