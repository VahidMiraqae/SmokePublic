import { Home as HomeIcon, Server, Workflow, Bell, Cpu, ClipboardList, GitBranch, Repeat, Mail, Ruler, Braces, Rocket, StickyNote, Clock, Send, ListChecks, Wrench, KeyRound, History, Archive, Timer, Code2, Clipboard, Network, Trash2, Variable, Cog, FolderUp, Calculator } from 'lucide-react'



// Flat, persistent navigation. No groups, no nesting; every destination
// is one click from anywhere.

export const navLinks = [
  { to: '/', label: 'Home', end: true, icon: HomeIcon },
  { to: '/hoster', label: 'Hoster', icon: Server },
  { to: '/git', label: 'Git', icon: GitBranch },
  { to: '/jira', label: 'Jira', icon: ClipboardList },
  { to: '/turns', label: 'Turns', icon: Repeat },

  { to: '/automation', label: 'Automation', end: true, icon: Workflow },

  { to: '/timetracker', label: 'Time', icon: Timer },
  { to: '/clipboard', label: 'Clipboard', icon: Clipboard },
  { to: '/snippets', label: 'Snippets', icon: Code2 },
  { to: '/tools', label: 'Tools', icon: Wrench },
  { to: '/vault', label: 'Vault', icon: KeyRound },
  { to: '/notifications', label: 'Notifications', icon: History },
  { to: '/backup', label: 'Backup', icon: Archive },
  { to: '/share', label: 'Share', icon: FolderUp },
  { to: '/todos', label: 'Todos', icon: ListChecks },
  { to: '/http', label: 'HTTP', icon: Send },
  { to: '/clocks', label: 'Clocks', icon: Clock },
  { to: '/notes', label: 'Notes', icon: StickyNote },
  { to: '/shortcuts', label: 'Shortcuts', icon: Rocket },
  { to: '/json', label: 'JSON', icon: Braces },
  { to: '/smtp', label: 'SMTP', icon: Mail },
  { to: '/meriam', label: 'Static Meriam', icon: Ruler },
  { to: '/gears', label: 'Gears', icon: Cog },
  { to: '/engineering', label: 'Engineering', icon: Calculator },
  { to: '/service', label: 'Service', icon: Cpu },
  { to: '/env', label: 'Environment', icon: Variable },
  { to: '/ports', label: 'Ports', icon: Network },
  { to: '/trash', label: 'Trash', icon: Trash2 },
  { to: '/toast', label: 'Toast', icon: Bell },
]
