import { lazy } from 'react'
import { Route } from 'react-router-dom'
import { Images, Calculator, Cog, Ruler, ArrowDownUp, Activity, PackageOpen } from 'lucide-react'

// Smoke-only sections. extras/ is excluded from SmokePublic (public-export.txt). The shared files
// read this file with import.meta.glob, so they need no change when it is left out.

const Gallery = lazy(() => import('../pages/Gallery.jsx'))
const Engineering = lazy(() => import('../pages/engineering/Engineering.jsx'))
const GearStudio = lazy(() => import('../pages/gear/GearStudio.jsx'))
const Meriam = lazy(() => import('../pages/meriam/Meriam.jsx'))
const DynMeriam = lazy(() => import('../pages/dynmeriam/Dynamic.jsx'))
const Transfers = lazy(() => import('../pages/Transfers.jsx'))
const Data = lazy(() => import('../pages/Data.jsx'))
const Handover = lazy(() => import('../pages/Handover.jsx'))

// Nav links by group label (sections.js).
export const extraNav = {
  Daily: [{ to: '/gallery', label: 'Gallery', icon: Images }],
  Work: [{ to: '/handover', label: 'Handover', icon: PackageOpen }],
  Tools: [
    { to: '/engineering', label: 'Engineering', icon: Calculator },
    { to: '/gears', label: 'Gears', icon: Cog },
    { to: '/meriam', label: 'Static Meriam', icon: Ruler },
    { to: '/dynmeriam', label: 'Dynamic Meriam', icon: Calculator },
  ],
  System: [
    { to: '/transfers', label: 'Transfers', icon: ArrowDownUp },
    { to: '/data', label: 'Data', icon: Activity },
  ],
}

// Routes (main.jsx).
export const extraRoutes = [
  <Route key="gallery" path="gallery" element={<Gallery />} />,
  <Route key="gears" path="gears" element={<GearStudio />} />,
  <Route key="engineering" path="engineering/*" element={<Engineering />} />,
  <Route key="meriam" path="meriam/*" element={<Meriam />} />,
  <Route key="dynmeriam" path="dynmeriam/*" element={<DynMeriam />} />,
  <Route key="transfers" path="transfers" element={<Transfers />} />,
  <Route key="data" path="data" element={<Data />} />,
  <Route key="handover" path="handover" element={<Handover />} />,
]

// [storage key, section] pairs for LAN access (lib/serverStore.js).
export const extraLanKeys = [['smoke.gear.params', 'gears']]
