// Shared loading placeholder. `label` completes the sentence:
// <Loading label="jobs" /> renders "Loading jobs…".
export default function Loading({ label, className = '' }) {
  const text = label ? `Loading ${label}…` : 'Loading…'
  // Smoke-drift indicator: small particles rise from a point and spread out (CSS in index.css).
  return (
    <p role="status" className={`text-secondary smoke-loading${className ? ` ${className}` : ''}`}>
      <span className="smoke-loader" aria-hidden="true"><i /><i /><i /><i /><i /></span>
      {text}
    </p>
  )
}
