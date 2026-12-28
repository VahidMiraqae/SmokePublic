import './lib/legacyKeys.js'
import React, { lazy, Suspense } from 'react'
import ReactDOM from 'react-dom/client'
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom'
import { ToastProvider } from './components/Toast.jsx'
import { PromptProvider } from './components/PromptDialog.jsx'
import ConfirmDialog from './components/ConfirmDialog.jsx'
import Layout from './components/Layout.jsx'
import TopBarStrip from './components/TopBarStrip.jsx'
import { initStore } from './lib/serverStore.js'
import Home from './pages/Home.jsx'
import Settings from './pages/Settings.jsx'

// Smoke-only routes come from extras/registry.jsx (none in SmokePublic).
const { extraRoutes = [] } = Object.values(import.meta.glob('./extras/registry.jsx', { eager: true }))[0] ?? {}

// Routes are code-split so the initial bundle only carries the shell plus the
// landing page. Git alone is ~34 kB built; most sessions never open it.
// The Suspense boundary lives inside Layout, so the shell stays put while a
// page chunk loads.
const ToastTester = lazy(() => import('./pages/ToastTester.jsx'))
const Automation = lazy(() => import('./pages/automation/Automation.jsx'))
const JobEditor = lazy(() => import('./pages/automation/JobEditor.jsx'))
const FlowDesigner = lazy(() => import('./pages/automation/FlowDesigner.jsx'))
const Hoster = lazy(() => import('./pages/Hoster.jsx'))
const Gateway = lazy(() => import('./pages/gateway/Gateway.jsx'))
const Git = lazy(() => import('./pages/Git.jsx'))
const Jira = lazy(() => import('./pages/Jira.jsx'))
const Diff = lazy(() => import('./pages/Diff.jsx'))
const Smtp = lazy(() => import('./pages/Smtp.jsx'))
const JsonViewer = lazy(() => import('./pages/JsonViewer.jsx'))
const MarkdownPreview = lazy(() => import('./pages/MarkdownPreview.jsx'))
const Shortcuts = lazy(() => import('./pages/Shortcuts.jsx'))
const Clocks = lazy(() => import('./pages/Clocks.jsx'))
const Minesweeper = lazy(() => import('./pages/games/Minesweeper.jsx'))
const GamePage = lazy(() => import('./pages/games/GamePage.jsx'))
const Prayer = lazy(() => import('./pages/Prayer.jsx'))
const Todos = lazy(() => import('./pages/Todos.jsx'))
const HttpClient = lazy(() => import('./pages/HttpClient.jsx'))
const TimeTracker = lazy(() => import('./pages/TimeTracker.jsx'))
const Usage = lazy(() => import('./pages/Usage.jsx'))
const Snippets = lazy(() => import('./pages/Snippets.jsx'))
const BankCards = lazy(() => import('./pages/BankCards.jsx'))
const ClipboardPage = lazy(() => import('./pages/Clipboard.jsx'))
const Downloads = lazy(() => import('./pages/Downloads.jsx'))
const Bearings = lazy(() => import('./pages/Bearings.jsx'))
const Tools = lazy(() => import('./pages/Tools.jsx'))
const Vault = lazy(() => import('./pages/Vault.jsx'))
const GitLab = lazy(() => import('./pages/GitLab.jsx'))
const Notifications = lazy(() => import('./pages/Notifications.jsx'))
const Backup = lazy(() => import('./pages/Backup.jsx'))
const Notes = lazy(() => import('./pages/Notes.jsx'))
const Messaging = lazy(() => import('./pages/Messaging.jsx'))
const Turns = lazy(() => import('./pages/turns/Turns.jsx'))
const RotationDetail = lazy(() => import('./pages/turns/RotationDetail.jsx'))
const Environment = lazy(() => import('./pages/Environment.jsx'))
const SystemInfo = lazy(() => import('./pages/SystemInfo.jsx'))
const Files = lazy(() => import('./pages/Files.jsx'))
const Ports = lazy(() => import('./pages/Ports.jsx'))
const Disk = lazy(() => import('./pages/Disk.jsx'))
const Trash = lazy(() => import('./pages/Trash.jsx'))
const Share = lazy(() => import('./pages/Share.jsx'))
const LanAccess = lazy(() => import('./pages/LanAccess.jsx'))
const Multitask = lazy(() => import('./pages/Multitask.jsx'))
const ShareIt = lazy(() => import('./pages/ShareIt.jsx'))

import { initTheme } from './theme.js'
import './index.css'

initTheme()

// Shown instead of the app when the Smoke backend cannot be reached. The app is not rendered then,
// so nothing can be saved over an empty list.
function showOffline() {
  const root = document.getElementById('root')
  root.style.cssText = 'display:flex;min-height:100vh;align-items:center;justify-content:center;flex-direction:column;gap:12px'
  const message = document.createElement('p')
  message.textContent = 'Smoke is not running. Start Smoke, then retry.'
  const retry = document.createElement('button')
  retry.className = 'btn btn-primary'
  retry.textContent = 'Retry'
  retry.onclick = () => location.reload()
  root.append(message, retry)
}

initStore().then(() => ReactDOM.createRoot(document.getElementById('root')).render(
  <React.StrictMode>
    <BrowserRouter>
      <ToastProvider>
        <PromptProvider>
        <Routes>
          {/* The diff viewer opens in its own window/tab, so it renders outside the
              shell -- full width, no sidebar. */}
          <Route path="/diff" element={<Suspense fallback={null}><Diff /></Suspense>} />
          {/* The WPF top bar window hosts this page (WebView2). No shell, no sidebar. */}
          <Route path="/topbar" element={<TopBarStrip />} />
          <Route path="/" element={<Layout />}>
            <Route index element={<Home />} />
            <Route path="settings" element={<Settings />} />
            <Route path="toast" element={<ToastTester />} />

            {/* Automation section */}
            <Route path="automation" element={<Automation />} />
            <Route path="automation/job/new" element={<JobEditor />} />
            <Route path="automation/job/:id" element={<JobEditor />} />
            <Route path="automation/workflow/new" element={<FlowDesigner />} />
            <Route path="automation/workflow/:id" element={<FlowDesigner />} />

            {/* Hoster section */}
            <Route path="hoster" element={<Hoster />} />

            {/* AI gateway section */}
            <Route path="gateway" element={<Gateway />} />

            {/* Git section */}
            <Route path="git" element={<Git />} />

            {/* Jira section */}
            <Route path="jira" element={<Jira />} />

            {/* Turns section */}
            <Route path="clocks" element={<Clocks />} />
            <Route path="prayer" element={<Prayer />} />

            {/* Games. /games is the old address of the page that held all three. */}
            <Route path="game" element={<Minesweeper />} />
            <Route path="chess" element={<GamePage kind="chess" />} />
            <Route path="battleship" element={<GamePage kind="battleship" />} />
            <Route path="connectfour" element={<GamePage kind="connectfour" />} />
            <Route path="games" element={<Navigate to="/chess" replace />} />

            <Route path="todos" element={<Todos />} />
            <Route path="http" element={<HttpClient />} />
            <Route path="timetracker" element={<TimeTracker />} />
            <Route path="usage" element={<Usage />} />
            <Route path="snippets" element={<Snippets />} />
            <Route path="cards" element={<BankCards />} />
            <Route path="clipboard" element={<ClipboardPage />} />
            <Route path="tools" element={<Tools />} />
            <Route path="downloads" element={<Downloads />} />
            <Route path="bearings" element={<Bearings />} />
            <Route path="vault" element={<Vault />} />
            <Route path="gitlab" element={<GitLab />} />
            <Route path="notifications" element={<Notifications />} />
            <Route path="backup" element={<Backup />} />
            <Route path="notes" element={<Notes />} />
            <Route path="messages" element={<Messaging />} />
            <Route path="turns" element={<Turns />} />
            <Route path="turns/:id" element={<RotationDetail />} />

            <Route path="multitask" element={<Multitask />} />
            <Route path="shortcuts" element={<Shortcuts />} />
            <Route path="json" element={<JsonViewer />} />
            <Route path="markdown" element={<MarkdownPreview />} />
            <Route path="smtp" element={<Smtp />} />
            {extraRoutes}

            <Route path="system" element={<SystemInfo />} />
            <Route path="files" element={<Files />} />
            <Route path="env" element={<Environment />} />
            <Route path="ports" element={<Ports />} />
            <Route path="disk" element={<Disk />} />
            <Route path="trash" element={<Trash />} />
            <Route path="share" element={<Share />} />
            <Route path="shareit" element={<ShareIt />} />
            <Route path="lan" element={<LanAccess />} />

            <Route path="*" element={<Navigate to="/" replace />} />
          </Route>
        </Routes>
        <ConfirmDialog />
        </PromptProvider>
      </ToastProvider>
    </BrowserRouter>
  </React.StrictMode>,
), showOffline)
