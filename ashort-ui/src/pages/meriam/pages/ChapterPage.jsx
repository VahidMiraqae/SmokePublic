import { Link, useParams } from 'react-router-dom'
import { chapters } from '../data/chapters.js'

export default function ChapterPage() {
  const { chapterId } = useParams()
  const chapter = chapters.find((c) => c.id === chapterId)

  if (!chapter) return <p className="mer-muted">Chapter not found.</p>

  return (
    <section>
      <div className="chapter-head">
        <h2>
          Chapter {chapter.number} &#8212; {chapter.title}
        </h2>
        <p className="mer-muted">{chapter.subtitle}</p>
      </div>

      {chapter.problems.length === 0 ? (
        <div className="empty">
          <p>No problems yet.</p>
          <p className="mer-muted">Ask to add the next problem in this chapter.</p>
        </div>
      ) : (
        <div className="problem-list">
          {chapter.problems.map((p) => (
            <Link key={p.id} to={`/meriam/ch/${chapter.id}/p/${p.id}`} className="problem-card">
              <span className="problem-label">{p.label}</span>
              <span className="problem-title">{p.title}</span>
              <span className={`difficulty ${p.difficulty.toLowerCase()}`}>{p.difficulty}</span>
            </Link>
          ))}
        </div>
      )}
    </section>
  )
}
