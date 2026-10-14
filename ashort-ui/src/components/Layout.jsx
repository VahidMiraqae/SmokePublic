import { useState } from 'react'
import { NavLink, Outlet } from 'react-router-dom'
import { Sun, Moon } from 'lucide-react'
import { navLinks } from '../sections.js'
import { getTheme, applyTheme } from '../theme.js'

export default function Layout() {
  const [theme, setTheme] = useState(getTheme)

  function toggleTheme() {
    const next = theme === 'dark' ? 'light' : 'dark'
    setTheme(next)
    applyTheme(next)
  }

  return (
    <div className="app">
      <aside className="sidebar">
        <div className="brand-row">
          <span className="brand">AShort</span>
          <button
            className="btn btn-ghost btn-icon btn-sm"
            onClick={toggleTheme}
            title={theme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
          >
            {theme === 'dark' ? <Sun /> : <Moon />}
          </button>
        </div>
        <nav>
          {navLinks.map((link) => {
            const Icon = link.icon
            return (
              <NavLink key={link.to} to={link.to} end={link.end}>
                {Icon && <Icon />}
                {link.label}
              </NavLink>
            )
          })}
        </nav>
      </aside>
      <main className="content">
        <Outlet />
      </main>
    </div>
  )
}
