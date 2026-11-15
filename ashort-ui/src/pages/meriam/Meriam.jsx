import { Routes, Route, Navigate } from 'react-router-dom'
import { chapters } from './data/chapters.js'
import ChapterTabs from './components/ChapterTabs.jsx'
import ChapterPage from './pages/ChapterPage.jsx'
import ProblemPage from './pages/ProblemPage.jsx'
import Calculator from './components/Calculator.jsx'
import './meriam.css'

// "Static Meriam" section: mounted at /meriam/* by main.jsx. All links use the
// BASE prefix; styles are scoped under .meriam (see meriam.css).
export const BASE = '/meriam'

export default function Meriam() {
  const home = `${BASE}/ch/${chapters[0].id}`

  return (
    <div className="meriam">
      <div className="mer-app">
        <div className="page-header">
          <div>
            <h1>Static Meriam</h1>
            <div className="subtitle">Meriam &amp; Kraige &#183; one problem at a time, chapter by chapter</div>
          </div>
        </div>

        <nav className="mer-tabs">
          <ChapterTabs />
        </nav>

        <main className="mer-content">
          <Routes>
            <Route path="ch/:chapterId" element={<ChapterPage />} />
            <Route path="ch/:chapterId/p/:problemId" element={<ProblemPage />} />
            <Route path="*" element={<Navigate to={home} replace />} />
          </Routes>
        </main>

        <Calculator />
      </div>
    </div>
  )
}
