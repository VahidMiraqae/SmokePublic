// Shared inline error text. Renders nothing when `message` is falsy.
// `prefix` is prepended verbatim when provided; `onRetry` adds a button that loads again.
export default function ErrorText({ message, prefix, className = '', onRetry }) {
  if (!message) return null
  return (
    <div className={`text-error${className ? ` ${className}` : ''}`} role="alert">
      {prefix}{message}
      {onRetry && <button className="btn btn-secondary btn-sm error-retry" onClick={onRetry}>Try again</button>}
    </div>
  )
}
