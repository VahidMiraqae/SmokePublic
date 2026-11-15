import { Link, useParams, Navigate } from 'react-router-dom'
import { chapters } from '../data/chapters.js'
import VectorCanvas from '../components/VectorCanvas.jsx'
import PlateCanvas from '../components/PlateCanvas.jsx'
import Whiteboard from "../components/Whiteboard.jsx"
import AnswerCheck from '../components/AnswerCheck.jsx'

export default function ProblemPage() {
  const { chapterId, problemId } = useParams()
  const chapter = chapters.find((c) => c.id === chapterId)
  const problem = chapter?.problems.find((p) => p.id === problemId)

  if (!chapter || !problem) return <Navigate to={`/meriam/ch/${chapterId}`} replace />

  return (
    <section>
      <Link to={`/meriam/ch/${chapter.id}`} className="back">
        &#8592; Chapter {chapter.number}
      </Link>

      <div className="problem-head">
        <div>
          <span className="problem-label">{problem.label}</span>{' '}
          <span className={`difficulty ${problem.difficulty.toLowerCase()}`}>{problem.difficulty}</span>
        </div>
        <h2>{problem.title}</h2>
      </div>

      <div className="problem-body">
        <div className="diagram">
          {problem.diagram ? (
            problem.diagram.forces ? (
              <Whiteboard key={problem.id}><VectorCanvas {...problem.diagram} /></Whiteboard>
            ) : (
              <Whiteboard key={problem.id}><PlateCanvas {...problem.diagram} /></Whiteboard>
            )
          ) : (
            <p className="mer-muted">No diagram for this problem.</p>
          )}
        </div>
        <div className="statement">
          {problem.statement.map((line, i) => (
            <p key={i}>{line}</p>
          ))}
          <p className="ask">{problem.ask}</p>
        </div>
      </div>

      {problem.answer ? <AnswerCheck answer={problem.answer} /> : null}
    </section>
  )
}
