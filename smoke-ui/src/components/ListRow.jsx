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

  const actionsNode = actions ? (
    <div
      className={`row-actions${actionsAlways ? ' always' : ''}`}
      onClick={(e) => e.stopPropagation()}
    >
      {actions}
    </div>
  ) : null

  // Without `trailing`, render actions directly so the DOM matches the
  // hand-written `.list-row > content + .row-actions` shape exactly.
  return (
    <div className={classes} style={style} onClick={onClick}>
      {leading}
      {trailing ? (
        <div className="flex gap-6 items-center">
          {trailing}
          {actionsNode}
        </div>
      ) : (
        actionsNode
      )}
    </div>
  )
}
