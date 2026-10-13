// Single source of truth for navigation sections.
// Each section is just a group of links; nothing is special-cased.
// The Automation Manager is simply one section among others.

export const sections = [
  {
    id: 'ashort',
    title: 'AShort',
    links: [
      { to: '/', label: 'Home', end: true },
      { to: '/toast', label: 'Toast Tester' },
    ],
  },
  {
    id: 'automation',
    title: 'Automation',
    links: [
      { to: '/automation', label: 'Jobs', end: true },
      { to: '/automation/sessions', label: 'Sessions' },
      { to: '/automation/settings', label: 'Settings' },
    ],
  },
]
