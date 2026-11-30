// Meaningful status indicator: green when running, neutral otherwise.
export default function StatusDot({ running = false, title }) {
  return <span className={`dot${running ? ' running' : ''}`} title={title} />
}
