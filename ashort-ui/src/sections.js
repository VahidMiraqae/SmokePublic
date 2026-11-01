import { Home as HomeIcon, Server, Workflow, Bell, Cpu, ClipboardList, GitBranch, Repeat } from 'lucide-react'



// Flat, persistent navigation. No groups, no nesting; every destination
// is one click from anywhere.

export const navLinks = [
  { to: '/', label: 'Home', end: true, icon: HomeIcon },
  { to: '/hoster', label: 'Hoster', icon: Server },
  { to: '/git', label: 'Git', icon: GitBranch },
  { to: '/jira', label: 'Jira', icon: ClipboardList },
  { to: '/turns', label: 'Turns', icon: Repeat },

  { to: '/automation', label: 'Automation', end: true, icon: Workflow },

  { to: '/service', label: 'Service', icon: Cpu },
  { to: '/toast', label: 'Toast', icon: Bell },
]
