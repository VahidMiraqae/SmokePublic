// Icon-button group. Each item: { key?, icon, title, onClick, disabled,
// variant, small, className, show }.
//
// `variant` maps to btn classes: 'primary' | 'secondary' | 'ghost' | 'danger'.
// Items with `show === false` are skipped; nothing renders when all are hidden.
// Clicks are stopped from propagating so the group is safe inside clickable rows.
export default function ActionButtons({ items, always = false, className = '' }) {
  const visible = (items || []).filter((item) => item && item.show !== false)
  if (visible.length === 0) return null

  return (
    <div
      className={`row-actions${always ? ' always' : ''}${className ? ` ${className}` : ''}`}
      onClick={(e) => e.stopPropagation()}
    >
      {visible.map((item, index) => {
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
      })}
    </div>
  )
}
