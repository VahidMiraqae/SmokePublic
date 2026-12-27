// Props that make a whole row or tile one button for the mouse and the keyboard: <div {...clickable(() => open(id))}>.
// A key pressed on a control inside the row belongs to that control, so only the row's own keys count.
export function clickable(onActivate) {
  return {
    role: 'button',
    tabIndex: 0,
    onClick: onActivate,
    onKeyDown: (e) => {
      if (e.target !== e.currentTarget || (e.key !== 'Enter' && e.key !== ' ')) return
      e.preventDefault()
      onActivate(e)
    },
  }
}
