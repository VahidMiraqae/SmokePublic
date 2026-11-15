import { Home as HomeIcon, Server, Workflow, Bell, Cpu, ClipboardList, GitBranch, Repeat, Mail, Ruler, Braces, Rocket } from 'lucide-react'



// Flat, persistent navigation. No groups, no nesting; every destination
// is one click from anywhere.

export const navLinks = [
  { to: '/', label: 'Home', end: true, icon: HomeIcon },
  { to: '/hoster', label: 'Hoster', icon: Server },
  { to: '/git', label: 'Git', icon: GitBranch },
  { to: '/jira', label: 'Jira', icon: ClipboardList },
  { to: '/turns', label: 'Turns', icon: Repeat },

  { to: '/automation', label: 'Automation', end: true, icon: Workflow },

  { to: '/shortcuts', label: 'Shortcuts', icon: Rocket },
  { to: '/json', label: 'JSON', icon: Braces },
  { to: '/smtp', label: 'SMTP', icon: Mail },
  { to: '/meriam', label: 'Static Meriam', icon: Ruler },
  { to: '/service', label: 'Service', icon: Cpu },
  { to: '/toast', label: 'Toast', icon: Bell },
]
