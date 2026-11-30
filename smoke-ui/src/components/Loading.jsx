// Shared loading placeholder. `label` completes the sentence:
// <Loading label="jobs" /> renders "Loading jobs…".
export default function Loading({ label, className = '' }) {
  const text = label ? `Loading ${label}…` : 'Loading…'
  return <p className={`text-secondary${className ? ` ${className}` : ''}`}>{text}</p>
}
