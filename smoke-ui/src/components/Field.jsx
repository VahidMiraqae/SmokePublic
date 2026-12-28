import { cloneElement, useId } from 'react'
import Info from './Info.jsx'

// One labelled control: <Field label="Name"><input .../></Field>. Ties the label to the control, so a click on it
// focuses the field and a screen reader names it. `hint` explains it, behind an (i) next to the label. `note` is the
// line under the control: only for what must be seen, such as a state or a warning.
export default function Field({ label, hint, note, children }) {
  const id = useId()
  const described = [hint && `${id}-hint`, note && `${id}-note`].filter(Boolean).join(' ')
  return (
    <div className="field">
      {hint
        ? <div className="field-head"><label htmlFor={id}>{label}</label><Info id={`${id}-hint`}>{hint}</Info></div>
        : <label htmlFor={id}>{label}</label>}
      {cloneElement(children, { id, 'aria-describedby': described || undefined })}
      {note && <div className="hint" id={`${id}-note`}>{note}</div>}
    </div>
  )
}
