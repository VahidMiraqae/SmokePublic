// Icon-button group. Each item: { key?, icon, title, onClick, disabled,
// variant, small, className, show }.
//
// `variant` maps to btn classes: 'primary' | 'secondary' | 'ghost' | 'danger'.
// Items with `show === false` are skipped; nothing renders when all are hidden.
//
// By default the buttons are wrapped in `.row-actions` (hover-revealed, stops
// click propagation). Pass `always` for an always-visible group, or `bare` to
// render just the buttons and let the caller supply the layout wrapper.
//
// `bare` contract: the caller's wrapper MUST stop click propagation (ListRow's
// `.row-actions` does), otherwise button clicks bubble to any row onClick.
export default function ActionButtons({ items, always = false, bare = false, className = '' }) {
  const visible = (items || []).filter((item) => item && item.show !== false)
  if (visible.length === 0) return null

  const buttons = visible.map((item, index) => {
    const Icon = item.icon
    const variant = item.variant || 'ghost'
    const classes = [
      'btn',
      `btn-${variant}`,
      'btn-icon',
      item.small && 'btn-sm',
      item.className,
    ].filter(Boolean).join(' ')
    return (
      <button
        key={item.key || `${item.title}-${index}`}
        className={classes}
        onClick={item.onClick}
        disabled={item.disabled}
        title={item.title}
      >
        <Icon />
      </button>
    )
  })

  if (bare) return <>{buttons}</>

  return (
    <div
      className={`row-actions${always ? ' always' : ''}${className ? ` ${className}` : ''}`}
      onClick={(e) => e.stopPropagation()}
    >
      {buttons}
    </div>
  )
}
