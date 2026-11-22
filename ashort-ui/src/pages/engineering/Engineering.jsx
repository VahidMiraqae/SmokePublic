import { Routes, Route, NavLink, Navigate, useLocation } from 'react-router-dom'
import PageHeader from '../../components/PageHeader.jsx'
import Statics from './tabs/Statics.jsx'
import Strength from './tabs/Strength.jsx'
import Dynamics from './tabs/Dynamics.jsx'
import Vibration from './tabs/Vibration.jsx'
import Mechanisms from './tabs/Mechanisms.jsx'
import Controls from './tabs/Controls.jsx'
import Thermo from './tabs/Thermo.jsx'
import Power from './tabs/Power.jsx'
import Fluids from './tabs/Fluids.jsx'
import Heat from './tabs/Heat.jsx'
import Machine from './tabs/Machine.jsx'
import Elements from './tabs/Elements.jsx'
import Elements2 from './tabs/Elements2.jsx'
import Manufacturing from './tabs/Manufacturing.jsx'
import Measurement from './tabs/Measurement.jsx'
import Materials from './tabs/Materials.jsx'
import MathTools from './tabs/MathTools.jsx'
import Algebra from './tabs/Algebra.jsx'
import Units from './tabs/Units.jsx'
import CheatSheets from './tabs/CheatSheets.jsx'
import './engineering.css'

// "Engineering" section: mounted at /engineering/* by main.jsx. Mechanical
// engineering comes first. Every tool runs in the browser; nothing is sent to the server.
export const BASE = '/engineering'

// Two-level navigation: area groups on top, the tools of the active group below.
const GROUPS = [
  {
    label: 'Mechanics',
    tabs: [
      { to: 'statics', label: 'Statics', element: <Statics /> },
      { to: 'strength', label: 'Strength', element: <Strength /> },
      { to: 'dynamics', label: 'Dynamics', element: <Dynamics /> },
      { to: 'vibration', label: 'Vibration', element: <Vibration /> },
      { to: 'mechanisms', label: 'Mechanisms', element: <Mechanisms /> },
      { to: 'controls', label: 'Controls', element: <Controls /> },
    ],
  },
  {
    label: 'Thermal and fluids',
    tabs: [
      { to: 'thermo', label: 'Thermo', element: <Thermo /> },
      { to: 'power', label: 'Power cycles', element: <Power /> },
      { to: 'fluids', label: 'Fluids', element: <Fluids /> },
      { to: 'heat', label: 'Heat transfer', element: <Heat /> },
    ],
  },
  {
    label: 'Design',
    tabs: [
      { to: 'machine', label: 'Machine design', element: <Machine /> },
      {
        to: 'elements',
        label: 'Machine elements',
        element: (
          <>
            <Elements />
            <Elements2 />
          </>
        ),
      },
      { to: 'manufacturing', label: 'Manufacturing', element: <Manufacturing /> },
      { to: 'materials', label: 'Materials', element: <Materials /> },
      { to: 'measurement', label: 'Measurement', element: <Measurement /> },
    ],
  },
  {
    label: 'Math',
    tabs: [
      { to: 'math', label: 'Calculus', element: <MathTools /> },
      { to: 'algebra', label: 'Linear algebra and stats', element: <Algebra /> },
      { to: 'units', label: 'Units', element: <Units /> },
    ],
  },
  {
    label: 'Reference',
    tabs: [{ to: 'sheets', label: 'Cheat sheets', element: <CheatSheets /> }],
  },
]

export default function Engineering() {
  // The path after /engineering/ names the tool; its group stays highlighted.
  const { pathname } = useLocation()
  const current = pathname.split('/')[2]
  const group = GROUPS.find((g) => g.tabs.some((t) => t.to === current)) ?? GROUPS[0]

  return (
    <div className="eng">
      <PageHeader title="Engineering" subtitle="Calculators, calculus tools and cheat sheets. SI units unless a label says otherwise." />
      <nav className="eng-groups">
        {GROUPS.map((g) => (
          <NavLink key={g.label} to={`${BASE}/${g.tabs[0].to}`} className={g === group ? 'active' : undefined}>
            {g.label}
          </NavLink>
        ))}
      </nav>
      <nav className="eng-tabs">
        {group.tabs.map((t) => (
          <NavLink key={t.to} to={`${BASE}/${t.to}`}>
            {t.label}
          </NavLink>
        ))}
      </nav>
      <main className="eng-body">
        <Routes>
          {GROUPS.flatMap((g) => g.tabs).map((t) => (
            <Route key={t.to} path={t.to} element={t.element} />
          ))}
          <Route path="*" element={<Navigate to={`${BASE}/statics`} replace />} />
        </Routes>
      </main>
    </div>
  )
}
