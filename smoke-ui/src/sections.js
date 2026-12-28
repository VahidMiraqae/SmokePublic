import { Home as HomeIcon, CreditCard, Bomb, ChessKnight, CircleDot, Cpu, Ship, MessageSquare, Share2, Server, Workflow, Bell, ClipboardList, GitBranch, Repeat, Mail, Braces, FileText, Rocket, StickyNote, Clock, Send, ListChecks, Wrench, KeyRound, History, Archive, Timer, Code2, Clipboard, Network, Trash2, Variable, FolderUp, FolderInput, Gauge, Sunrise, LayoutGrid, GitMerge, HardDrive, Download, Activity } from 'lucide-react'

// Navigation is grouped. "Daily" holds what is used most days; "Work" holds
// development tools; "Tools" holds utilities and calculators; "System" holds
// occasional pages and starts hidden (hiddenByDefault), so the sidebar stays short.
// Every page is still reachable from the command palette (navLinks).

export const homeLink = { to: '/', label: 'Home', end: true, icon: HomeIcon }

const baseGroups = [
  {
    label: 'Daily',
    links: [
      { to: '/multitask', label: 'Multitask', icon: LayoutGrid },
      { to: '/timetracker', label: 'Time', icon: Timer },
      { to: '/usage', label: 'Usage', icon: Gauge },
      { to: '/todos', label: 'Todos', icon: ListChecks },
      { to: '/notes', label: 'Notes', icon: StickyNote },
      { to: '/messages', label: 'Messages', icon: MessageSquare },
      { to: '/clipboard', label: 'Clipboard', icon: Clipboard },
      { to: '/snippets', label: 'Snippets', icon: Code2 },
      { to: '/clocks', label: 'Clocks', icon: Clock },
      { to: '/prayer', label: 'Prayer', icon: Sunrise },
      { to: '/shortcuts', label: 'Shortcuts', icon: Rocket },
      { to: '/shareit', label: 'ShareIt', icon: Send },
    ],
  },
  {
    label: 'Work',
    links: [
      { to: '/hoster', label: 'Hoster', icon: Server },
      { to: '/gateway', label: 'AI gateway', icon: Activity },
      { to: '/git', label: 'Git', icon: GitBranch },
      { to: '/jira', label: 'Jira', icon: ClipboardList },
      { to: '/gitlab', label: 'GitLab', icon: GitMerge },
      { to: '/turns', label: 'Turns', icon: Repeat },
      { to: '/automation', label: 'Automation', end: true, icon: Workflow },
      { to: '/http', label: 'HTTP', icon: Send },
      { to: '/json', label: 'JSON', icon: Braces },
      { to: '/markdown', label: 'Markdown', icon: FileText },
    ],
  },
  {
    label: 'Tools',
    links: [
      { to: '/tools', label: 'Tools', icon: Wrench },
      { to: '/files', label: 'File plans', icon: FolderInput },
      { to: '/downloads', label: 'Downloads', icon: Download },
      { to: '/bearings', label: 'Bearings', icon: CircleDot },
      { to: '/cards', label: 'Bank cards', icon: CreditCard },
      { to: '/vault', label: 'Vault', icon: KeyRound },
    ],
  },
  {
    label: 'Games',
    links: [
      { to: '/game', label: 'Minesweeper', icon: Bomb },
      { to: '/chess', label: 'Chess', icon: ChessKnight },
      { to: '/battleship', label: 'Battleship', icon: Ship },
      { to: '/connectfour', label: 'Connect Four', icon: CircleDot },
    ],
  },
  {
    label: 'System',
    hiddenByDefault: true,
    links: [
      { to: '/system', label: 'System info', icon: Cpu },
      { to: '/env', label: 'Environment', icon: Variable },
      { to: '/ports', label: 'Ports', icon: Network },
      { to: '/disk', label: 'Disk', icon: HardDrive },
      { to: '/notifications', label: 'Notifications', icon: History },
      { to: '/backup', label: 'Backup', icon: Archive },
      { to: '/share', label: 'Share', icon: FolderUp },
      { to: '/trash', label: 'Trash', icon: Trash2 },
      { to: '/smtp', label: 'SMTP', icon: Mail },
      { to: '/toast', label: 'Toast', icon: Bell },
      { to: '/lan', label: 'LAN access', icon: Share2 },
    ],
  },
]

// Smoke-only links come from extras/registry.jsx (none in SmokePublic) and are added to their group.
const extra = Object.values(import.meta.glob('./extras/registry.jsx', { eager: true }))[0] ?? {}
export const navGroups = baseGroups.map((g) => ({ ...g, links: [...g.links, ...(extra.extraNav?.[g.label] ?? [])] }))

// What the top bar and the dock can show. Each gets a switch for either place on the Settings page.
export const barItems = [
  { owner: 'clock', label: 'Date and time' },
  { owner: 'automation', label: 'Failed automation jobs' },
  { owner: 'sync', label: 'GitHub sync problems' },
  { owner: 'backup', label: 'Failed backups' },
  { owner: 'todos', label: 'Due todos' },
  { owner: 'messages', label: 'Unread messages' },
  { owner: 'prayer', label: 'Prayer times' },
  { owner: 'usage', label: 'Usage' },
  { owner: 'gitlab', label: 'GitLab merge requests' },
  { owner: 'turns', label: 'Turns' },
]

// Every destination, for the command palette.
export const navLinks = [homeLink, ...navGroups.flatMap((g) => g.links)]
