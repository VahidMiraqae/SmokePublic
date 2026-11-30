// Page header: title + subtitle on the left, optional actions on the right.
// One primary action per screen; anything secondary goes in `actions`.
//
// `actionsClassName` overrides the default flex wrapper so call sites keep
// their exact layout (`flex gap-8 items-center`, `segmented`, `flex gap-6`, ...).
// When `actions` is null nothing is rendered on the right.
export default function PageHeader({ title, subtitle, actions, actionsClassName }) {
  return (
    <div className="page-header">
      <div>
        <h1>{title}</h1>
        {subtitle && <div className="subtitle">{subtitle}</div>}
      </div>
      {actions && (
        <div className={actionsClassName || 'flex gap-6 items-center'}>{actions}</div>
      )}
    </div>
  )
}
