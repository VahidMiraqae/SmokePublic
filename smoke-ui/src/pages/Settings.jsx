import { useEffect, useRef, useState } from 'react'
import { useOutletContext, useSearchParams } from 'react-router-dom'
import { Copy } from 'lucide-react'
import UpdatesSection from '../updates/UpdatesSection.jsx'
import { startupApi, smokeApi } from '../api.js'
import { useToast } from '../components/Toast.jsx'
import PageShell from '../components/PageShell.jsx'
import Panel, { PanelRow } from '../components/Panel.jsx'
import SectionPicker from '../components/SectionPicker.jsx'
import Segmented from '../components/Segmented.jsx'
import Loading from '../components/Loading.jsx'
import { useCopy } from '../lib/useCopy.js'
import { notifyTopbarChanged } from '../lib/topbar.js'
import Bars from './settings/Bars.jsx'
import LanAccess from './settings/LanAccess.jsx'
import Workspaces from './settings/Workspaces.jsx'

const TABS = [
  { key: 'general', label: 'General' },
  { key: 'workspaces', label: 'Workspaces' },
  { key: 'lan', label: 'LAN access' },
]
const THEMES = [{ value: 'light', label: 'Light' }, { value: 'dark', label: 'Dark' }]

// Smoke is local, so Claude Code needs no token.
const CLAUDE_COMMAND = 'claude mcp add --transport http smoke http://localhost:5253/mcp'

export default function Settings() {
  const { hiddenNav, toggleNavShown, theme, toggleTheme } = useOutletContext()
  // The tab is in the address, so the menu, a link or a second pane can open it directly.
  const [params, setParams] = useSearchParams()
  const tab = TABS.some((t) => t.key === params.get('tab')) ? params.get('tab') : 'general'
  const setTab = (key) => setParams((p) => { p.set('tab', key); return p }, { replace: true })
  const copy = useCopy()
  const [loading, setLoading] = useState(true)
  const [startup, setStartup] = useState(false)
  const [startupBusy, setStartupBusy] = useState(false)
  const [topbarMuted, setTopbarMuted] = useState([])
  const [topbarStrip, setTopbarStrip] = useState([])
  const [topbarHidden, setTopbarHidden] = useState([]) // icons hidden on their own, by key
  const topbarBusyRef = useRef(false)
  const [topbarBusy, setTopbarBusy] = useState(false)
  const toast = useToast()

  useEffect(() => {
    Promise.all([
      startupApi.getStartup().then((r) => setStartup(r.enabled)).catch(() => {}),
      smokeApi.getTopbarNotify().then((r) => { setTopbarMuted(r.muted); setTopbarStrip(r.strip ?? []); setTopbarHidden(r.hidden ?? []) }).catch(() => {}),
    ]).finally(() => setLoading(false))
  }, [])

  async function toggleStartup(enabled) {
    if (startupBusy) return
    setStartupBusy(true)
    setStartup(enabled)
    try {
      const r = await startupApi.setStartup(enabled)
      setStartup(r.enabled)
      toast(enabled ? 'Smoke will run at startup.' : 'Smoke will not run at startup.')
    } catch (e) {
      setStartup(!enabled)
      toast(e.message, 'error')
    } finally {
      setStartupBusy(false)
    }
  }

  // Shows or hides one item in the top bar ('strip') or the dock.
  async function toggleBarItem(place, owner, enabled) {
    if (topbarBusyRef.current) return
    topbarBusyRef.current = true
    setTopbarBusy(true)
    // The dock stores what is off, the top bar what is on.
    const inStrip = place === 'strip'
    const [before, setList] = inStrip ? [topbarStrip, setTopbarStrip] : [topbarMuted, setTopbarMuted]
    setList(enabled === inStrip ? [...before, owner] : before.filter((o) => o !== owner))
    try {
      if (inStrip) setList((await smokeApi.setTopbarStrip(owner, enabled)).strip)
      else setList((await smokeApi.setTopbarNotify(owner, enabled)).muted)
      notifyTopbarChanged()
    } catch (e) {
      setList(before)
      toast(e.message, 'error')
    } finally {
      topbarBusyRef.current = false
      setTopbarBusy(false)
    }
  }

  // Shows or hides one dock icon by key. Hiding happens by right-clicking the icon; Settings gives it back.
  async function toggleTopbarIcon(key, enabled) {
    if (topbarBusyRef.current) return
    topbarBusyRef.current = true
    setTopbarBusy(true)
    try {
      const r = await smokeApi.setTopbarIcon(key, enabled)
      setTopbarHidden(r.hidden)
      toast(enabled ? 'The icon is back in the dock.' : 'The icon is hidden from the dock.')
    } catch (e) {
      toast(e.message, 'error')
    } finally {
      topbarBusyRef.current = false
      setTopbarBusy(false)
    }
  }

  return (
    <PageShell title="Settings" sections={TABS} activeSection={tab} onSectionChange={setTab}>
      {tab === 'general' && (loading ? <Loading label="settings" /> : (
        <div className="panels">
          <Panel title="Smoke">
            <PanelRow label="Run at startup">
              <input type="checkbox" aria-label="Run at startup" checked={startup} disabled={startupBusy} onChange={(e) => toggleStartup(e.target.checked)} />
            </PanelRow>
            <PanelRow label="Theme">
              <Segmented label="Theme" options={THEMES} value={theme} onChange={(value) => { if (value !== theme) toggleTheme() }} />
            </PanelRow>
            <PanelRow label="Claude Code" info="Copies a command. Run it in a terminal once, and Claude Code reports its usage to Smoke while Smoke is running.">
              <button className="btn btn-secondary btn-sm" title={CLAUDE_COMMAND} onClick={() => copy(CLAUDE_COMMAND)}><Copy /> Copy command</button>
            </PanelRow>
          </Panel>

          <UpdatesSection />

          <Bars strip={topbarStrip} muted={topbarMuted} toggle={toggleBarItem} hidden={topbarHidden} toggleIcon={toggleTopbarIcon} busy={topbarBusy} />

          <Panel title="Menu" info="The sections in the menu on the left. A hidden one still opens with Ctrl+K.">
            <SectionPicker isOn={(key) => !hiddenNav.includes(key)} onChange={toggleNavShown} />
          </Panel>
        </div>
      ))}
      {tab === 'workspaces' && <Workspaces />}
      {tab === 'lan' && <LanAccess />}
    </PageShell>
  )
}
