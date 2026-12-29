// One choice out of a few, all visible: <Segmented label="Strength" options={[{ value, label }]} value={v} onChange={setV} />.
// An option with an `icon` shows that alone, and its label is the tooltip.
// `label` is the accessible name; put the control in a Field when the name should also be shown.
export default function Segmented({ label, options, value, onChange, id }) {
  return (
    <div className="segmented" role="group" aria-label={label} id={id}>
      {options.map((o) => (
        <button key={o.value} type="button" aria-pressed={o.value === value}
          className={`segmented-item${o.value === value ? ' active' : ''}`} onClick={() => onChange(o.value)}
          title={o.icon && o.label} aria-label={o.icon && o.label}>
          {o.icon ? <o.icon /> : o.label}
        </button>
      ))}
    </div>
  )
}
