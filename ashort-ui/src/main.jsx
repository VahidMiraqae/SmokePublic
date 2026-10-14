import React from 'react'
import ReactDOM from 'react-dom/client'
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom'
import { ToastProvider } from './components/Toast.jsx'
import Layout from './components/Layout.jsx'
import Home from './pages/Home.jsx'
import ToastTester from './pages/ToastTester.jsx'
import Automation from './pages/automation/Automation.jsx'
import JobEditor from './pages/automation/JobEditor.jsx'
import Hoster from './pages/Hoster.jsx'
import Git from './pages/Git.jsx'
import Jira from './pages/Jira.jsx'

import Service from './pages/Service.jsx'

import { initTheme } from './theme.js'
import './index.css'

initTheme()

ReactDOM.createRoot(document.getElementById('root')).render(
  <React.StrictMode>
    <BrowserRouter>
      <ToastProvider>
        <Routes>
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



            {/* Service section */}
            <Route path="service" element={<Service />} />

            <Route path="*" element={<Navigate to="/" replace />} />
          </Route>
        </Routes>
      </ToastProvider>
    </BrowserRouter>
  </React.StrictMode>,
)
