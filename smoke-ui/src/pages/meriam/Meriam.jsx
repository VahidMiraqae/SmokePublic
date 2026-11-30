import { Routes, Route, Navigate } from 'react-router-dom'
import { chapters } from './data/chapters.js'
import ChapterTabs from './components/ChapterTabs.jsx'
import ChapterPage from './pages/ChapterPage.jsx'
import ProblemPage from './pages/ProblemPage.jsx'
import Calculator from './components/Calculator.jsx'
import { MeriamContext } from './context.js'
import './meriam.css'

// "Static Meriam" section: mounted at /meriam/* by main.jsx. All links use the
// BASE prefix; styles are scoped under .meriam (see meriam.css).
export const BASE = '/meriam'

export default function Meriam({ base = BASE, list = chapters, title = 'Static Meriam', subtitle = 'Meriam & Kraige · one problem at a time, chapter by chapter' }) {
  const home = `${base}/ch/${list[0].id}`

  return (
    <MeriamContext.Provider value={{ base, chapters: list }}>
    <div className="meriam">
      <div className="mer-app">
        <div className="page-header">
          <div>
            <h1>{title}</h1>
            <div className="subtitle">{subtitle}</div>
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
    </MeriamContext.Provider>
  )
}
