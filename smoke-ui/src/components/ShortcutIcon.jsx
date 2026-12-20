import { useState } from 'react'
import { FileText, FolderOpen, Globe, SquareTerminal } from 'lucide-react'

// Icon by what the shortcut opens: a link, a program, a file or a folder. A link shows its own favicon
// when one can be fetched, and falls back to the link icon when it cannot.
const KIND_ICONS = { web: Globe, command: SquareTerminal, file: FileText, folder: FolderOpen }

export function kindOf(s) {
  if (s.kind === 'command' || s.kind === 'powershell') return 'command'
  if (/^https?:\/\//i.test(s.target)) return 'web'
  return /\.[^\\/]+$/.test(s.target) ? 'file' : 'folder'
}

// Used by the Shortcuts page, the chip strip under the window title and the dock, so all three
// show the same icon for the same shortcut.
export default function ShortcutIcon({ s, size = 16 }) {
  const [failed, setFailed] = useState(false)
  const kind = kindOf(s)
  if (kind === 'web' && !failed) {
    try {
      const src = `${new URL(s.target).origin}/favicon.ico`
      return <img src={src} alt="" width={size} height={size} onError={() => setFailed(true)} />
    } catch {
      // Not a parsable URL: fall back to the generic link icon.
    }
  }
  const Icon = KIND_ICONS[kind]
  return <Icon size={size} style={{ flex: '0 0 auto' }} />
}