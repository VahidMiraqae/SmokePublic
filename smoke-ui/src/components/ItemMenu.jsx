import { useEffect, useState } from 'react'
import { MoreVertical } from 'lucide-react'
import { useToast } from './Toast.jsx'
import { shareModuleFor, travelKindFor } from '../lib/itemActions.js'
import ShareDialog from './ShareDialog.jsx'
import MoveToWorkspaceDialog from './MoveToWorkspaceDialog.jsx'

// The menu every item has, in one place. A page passes what only it knows (`extra`) and how to delete; the three
// things any item can do - share it, copy it to another workspace, move it there - are built here once, together with
// the dialogs they open, so no page writes them again. Which kinds of item can be shared or travel is decided in
// lib/itemActions.js.
//
// `item` is { kind, id, title }. The anchor is position:relative, so the caller only has to keep it out of the way of
// the row's own click (it stops propagation itself).
//
// `canMove` is false when the page's own delete can fail after the copy has landed - a person used in a rotation, the
// last multitask view: a move is two calls and cannot be atomic, so such an item is offered as a copy only.
export default function ItemMenu({
  item,
  extra = [],
  onDelete,
  deleteLabel = 'Delete',
  canMove = true,
  onChanged,
  kebabClassName = 'item-kebab',
  className = '',
  title = 'More',
}) {
  const toast = useToast()
  const [open, setOpen] = useState(false)
  const [dialog, setDialog] = useState(null) // null | 'share' | 'copy' | 'move'

  useEffect(() => {
    if (!open) return
    const onKey = (e) => { if (e.key === 'Escape') setOpen(false) }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [open])

  const shareModule = shareModuleFor(item.kind)
  const travelKind = travelKindFor(item.kind)

  const actions = [
    ...extra,
    shareModule && { label: 'Share with a member...', onClick: () => setDialog('share') },
    travelKind && { label: 'Copy to workspace...', onClick: () => setDialog('copy') },
    travelKind && canMove && { label: 'Move to workspace...', onClick: () => setDialog('move') },
    onDelete && { label: deleteLabel, danger: true, onClick: onDelete },
  ].filter(Boolean)

  if (actions.length === 0) return null

  const afterShare = (r) => {
    setDialog(null)
    if (r.sent === false) toast(`The offer did not go through: ${r.error || 'the member could not be reached'}`, 'error')
    else toast(`Offer sent to ${r.peerName}. They decide whether to take it.`, 'success')
    onChanged?.()
  }

  const afterMove = (r, workspaceName) => {
    setDialog(null)
    toast(r.moved ? `Moved "${item.title}" to ${workspaceName}.` : `Copied "${item.title}" to ${workspaceName}.`, 'success')
    // A move takes the item out of this workspace. When a store owns it the backend has already done that; when the
    // page holds the list itself, its own delete is what removes the row, so nothing is written over the copy.
    if (r.moved && r.removedHere === false) onDelete?.({ viaMove: true })
    onChanged?.()
  }

  return (
    <>
      <span className={`item-menu-anchor${className ? ` ${className}` : ''}`}
        onClick={(e) => e.stopPropagation()} onKeyDown={(e) => e.stopPropagation()}>
        <button
          className={`btn btn-ghost btn-sm btn-icon ${kebabClassName}${open ? ' open' : ''}`}
          title={title} aria-label={title} aria-expanded={open}
          onClick={() => setOpen(!open)}
        >
          <MoreVertical />
        </button>

        {open && (
          <>
            <div className="menu-backdrop" onMouseDown={() => setOpen(false)}
              onContextMenu={(e) => { e.preventDefault(); setOpen(false) }} />
            <div className="menu item-menu" role="menu">
              {actions.map((a) => (
                <button key={a.label} role="menuitem" className={`menu-item${a.danger ? ' danger' : ''}`}
                  disabled={a.disabled} onClick={() => { setOpen(false); a.onClick() }}>
                  {a.label}
                </button>
              ))}
            </div>
          </>
        )}
      </span>

      {/* The dialogs open inside the row, so their backdrop must not pass a click on to the row either: on a shortcut
          that click would run the program, and on a note card it would open the editor. */}
      {(dialog === 'share' || dialog === 'copy' || dialog === 'move') && (
        <div onClick={(e) => e.stopPropagation()}>
          {dialog === 'share' && (
            <ShareDialog item={item} module={shareModule} onClose={() => setDialog(null)} onSent={afterShare} />
          )}
          {(dialog === 'copy' || dialog === 'move') && (
            <MoveToWorkspaceDialog item={item} kind={travelKind} move={dialog === 'move'}
              onClose={() => setDialog(null)} onDone={afterMove} />
          )}
        </div>
      )}
    </>
  )
}