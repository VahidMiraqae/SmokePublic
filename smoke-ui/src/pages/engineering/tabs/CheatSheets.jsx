import { Calc, Choice, useForm } from '../common.jsx'
import { SHEETS } from '../data/sheets.js'

// Reference tables: pick a sheet, or type in the search box to find a formula in any sheet.
export default function CheatSheets() {
  const form = useForm('sheets.view', { sheet: 'statics', query: '' })
  const { sheet, query } = form.vals
  const q = query.trim().toLowerCase()

  const current = SHEETS.find((s) => s.id === sheet) ?? SHEETS[0]
  const matches = q
    ? SHEETS.flatMap((s) =>
        s.rows.filter((r) => r.join(' ').toLowerCase().includes(q)).map((r) => ({ sheet: s.title, row: r })),
      )
    : current.rows.map((row) => ({ sheet: current.title, row }))

  return (
    <Calc
      title={q ? 'Search all sheets' : current.title}
      note={q ? `${matches.length} match${matches.length === 1 ? '' : 'es'} for "${query.trim()}"` : 'Formulas are plain text. Units are SI unless a note says otherwise.'}
    >
      <div className="eng-inputs">
        <Choice label="Sheet" value={sheet} onChange={(v) => form.set('sheet', v)} options={SHEETS.map((s) => [s.id, s.title])} />
        <label className="eng-field">
          <span className="eng-label">Search formulas</span>
          <input type="search" value={query} placeholder="e.g. bending, Reynolds, Laplace" onChange={(e) => form.set('query', e.target.value)} />
        </label>
      </div>
      <table className="eng-table">
        <thead>
          <tr>
            {q && <th>Sheet</th>}
            <th>Quantity</th>
            <th>Formula</th>
            <th>Notes</th>
          </tr>
        </thead>
        <tbody>
          {matches.map(({ sheet: title, row: [name, formula, note] }, i) => (
            <tr key={`${title}-${name}-${i}`}>
              {q && <td className="text-secondary">{title}</td>}
              <td>{name}</td>
              <td className="eng-formula">{formula}</td>
              <td className="text-secondary">{note}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {matches.length === 0 && <p className="text-secondary eng-note">Nothing matches that search.</p>}
    </Calc>
  )
}
