import React, { lazy, Suspense } from 'react'
import ReactDOM from 'react-dom/client'
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom'
import { ToastProvider } from './components/Toast.jsx'
import Layout from './components/Layout.jsx'
import Home from './pages/Home.jsx'

// Routes are code-split so the initial bundle only carries the shell plus the
// landing page. Git alone is ~34 kB built; most sessions never open it.
// The Suspense boundary lives inside Layout, so the shell stays put while a
// page chunk loads.
const ToastTester = lazy(() => import('./pages/ToastTester.jsx'))
const Automation = lazy(() => import('./pages/automation/Automation.jsx'))
const JobEditor = lazy(() => import('./pages/automation/JobEditor.jsx'))
const Hoster = lazy(() => import('./pages/Hoster.jsx'))
const Git = lazy(() => import('./pages/Git.jsx'))
const Jira = lazy(() => import('./pages/Jira.jsx'))
const Diff = lazy(() => import('./pages/Diff.jsx'))
const Service = lazy(() => import('./pages/Service.jsx'))
const Meriam = lazy(() => import('./pages/meriam/Meriam.jsx'))
const Smtp = lazy(() => import('./pages/Smtp.jsx'))
const JsonViewer = lazy(() => import('./pages/JsonViewer.jsx'))
const Shortcuts = lazy(() => import('./pages/Shortcuts.jsx'))
const Turns = lazy(() => import('./pages/turns/Turns.jsx'))
const RotationDetail = lazy(() => import('./pages/turns/RotationDetail.jsx'))

import { initTheme } from './theme.js'
import './index.css'

initTheme()

ReactDOM.createRoot(document.getElementById('root')).render(
  <React.StrictMode>
    <BrowserRouter>
      <ToastProvider>
        <Routes>
          {/* The diff viewer opens in its own window/tab, so it renders outside the
              shell -- full width, no sidebar. */}
          <Route path="/diff" element={<Suspense fallback={null}><Diff /></Suspense>} />
          <Route path="/" element={<Layout />}>
            <Route index element={<Home />} />
            <Route path="toast" element={<ToastTester />} />

            {/* Automation section */}
            <Route path="automation" element={<Automation />} />
            <Route path="automation/job/new" element={<JobEditor />} />
            <Route path="automation/job/:id" element={<JobEditor />} />

            {/* Hoster section */}
            <Route path="hoster" element={<Hoster />} />

            {/* Git section */}
            <Route path="git" element={<Git />} />

            {/* Jira section */}
            <Route path="jira" element={<Jira />} />

            {/* Turns section */}
            <Route path="turns" element={<Turns />} />
            <Route path="turns/:id" element={<RotationDetail />} />

            <Route path="shortcuts" element={<Shortcuts />} />
            <Route path="json" element={<JsonViewer />} />
            <Route path="smtp" element={<Smtp />} />
            <Route path="meriam/*" element={<Meriam />} />

            {/* Service section */}
            <Route path="service" element={<Service />} />

            <Route path="*" element={<Navigate to="/" replace />} />
          </Route>
        </Routes>
      </ToastProvider>
    </BrowserRouter>
  </React.StrictMode>,
)
