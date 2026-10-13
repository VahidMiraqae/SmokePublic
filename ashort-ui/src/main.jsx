import React from 'react'
import ReactDOM from 'react-dom/client'
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom'
import { ToastProvider } from './components/Toast.jsx'
import Layout from './components/Layout.jsx'
import Home from './pages/Home.jsx'
import ToastTester from './pages/ToastTester.jsx'
import Dashboard from './pages/automation/Dashboard.jsx'
import JobEditor from './pages/automation/JobEditor.jsx'
import Sessions from './pages/automation/Sessions.jsx'
import Settings from './pages/automation/Settings.jsx'
import './index.css'

ReactDOM.createRoot(document.getElementById('root')).render(
  <React.StrictMode>
    <BrowserRouter>
      <ToastProvider>
        <Routes>
          <Route path="/" element={<Layout />}>
            <Route index element={<Home />} />
            <Route path="toast" element={<ToastTester />} />

            {/* Automation section */}
            <Route path="automation" element={<Dashboard />} />
            <Route path="automation/job/new" element={<JobEditor />} />
            <Route path="automation/job/:id" element={<JobEditor />} />
            <Route path="automation/sessions" element={<Sessions />} />
            <Route path="automation/settings" element={<Settings />} />

            <Route path="*" element={<Navigate to="/" replace />} />
          </Route>
        </Routes>
      </ToastProvider>
    </BrowserRouter>
  </React.StrictMode>,
)
