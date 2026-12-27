import { cloneElement, useId } from 'react'

// One labelled control: <Field label="Name"><input .../></Field>. Ties the label to the control, so a click on it
// focuses the field and a screen reader names it. `hint` is the line under it.
export default function Field({ label, hint, children }) {
  const id = useId()
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      {cloneElement(children, { id, 'aria-describedby': hint ? `${id}-hint` : undefined })}
      {hint && <div className="hint" id={`${id}-hint`}>{hint}</div>}
    </div>
  )
}
