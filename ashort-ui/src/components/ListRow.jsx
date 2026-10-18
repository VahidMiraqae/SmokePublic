// A row in a `.list`: leading content on the left, optional always-visible
// `trailing` content and hover-revealed `actions` on the right.
// Actions are wrapped so their clicks do not reach the row's onClick.
export default function ListRow({
  leading,
  trailing,
  actions,
  selected = false,
  inactive = false,
  actionsAlways = false,
  onClick,
  className = '',
  style,
}) {
  const classes = [
    'list-row',
    selected && 'selected',
    inactive && 'inactive',
    className,
  ].filter(Boolean).join(' ')

  const hasRight = trailing || actions

  return (
    <div className={classes} style={style} onClick={onClick}>
      {leading}
      {hasRight && (
        <div className="flex gap-6 items-center">
          {trailing}
          {actions && (
            <div
              className={`row-actions${actionsAlways ? ' always' : ''}`}
              onClick={(e) => e.stopPropagation()}
            >
              {actions}
            </div>
          )}
        </div>
      )}
    </div>
  )
}
