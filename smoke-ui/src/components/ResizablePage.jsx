import { useRef, useState } from 'react'
import { GripVertical } from 'lucide-react'

const clamp = (w, min, max) => Math.min(max, Math.max(min, w))

// A page starts at the left edge like every other, so titles stay in one place from section to section.
// A page whose width the user can drag with the grip on its right edge. The width is remembered per storageKey.
export default function ResizablePage({ storageKey, defaultWidth, min = 480, max = 1600, children }) {
  const [width, setWidth] = useState(() => clamp(Number(localStorage.getItem(storageKey)) || defaultWidth, min, max))
  const drag = useRef(null)
  // The page fills at least the visible height, and the grip is sticky at 50% of the scrolling area,
  // so it stays at the vertical center of the window while the page scrolls.
  return (
    <div style={{ display: 'flex', width: `min(${width}px, 100%)`, maxWidth: '100%', minHeight: '100%' }}>
      <div style={{ flex: 1, minWidth: 0 }}>{children}</div>
      <div style={{ position: 'sticky', top: '50%', alignSelf: 'flex-start', height: 0, width: 0, zIndex: 1 }}>
        <div
          title="Drag to resize"
          onPointerDown={(e) => { drag.current = { x: e.clientX, w: width }; e.currentTarget.setPointerCapture(e.pointerId) }}
          onPointerMove={(e) => { const d = drag.current; if (d) setWidth(clamp(d.w + e.clientX - d.x, min, max)) }}
          onPointerUp={() => { if (!drag.current) return; drag.current = null; localStorage.setItem(storageKey, String(width)) }}
          onPointerCancel={() => { drag.current = null }}
          style={{ position: 'absolute', left: 2, top: 0, transform: 'translateY(-50%)', cursor: 'col-resize', color: 'var(--muted, #888)', touchAction: 'none', display: 'flex', alignItems: 'center', padding: 2 }}
        >
          <GripVertical size={16} />
        </div>
      </div>
    </div>
  )
}
