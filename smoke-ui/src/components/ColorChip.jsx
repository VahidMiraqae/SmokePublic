// A tinted chip for the status or priority of a ticket. The colour is a solid hex from the palette the user chose in the
// Jira section; the background is the same colour at low alpha so the text stays readable in both themes. Unknown names
// fall back to neutral gray.
export default function ColorChip({ name, colors, title }) {
  if (!name) return <span className="text-secondary">—</span>
  const color = colors?.[name] ?? '#6b7280'
  return (
    <span className="jira-chip" style={{ borderColor: color, color }} title={title}>
      {name}
    </span>
  )
}
