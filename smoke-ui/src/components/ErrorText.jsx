// Shared inline error text. Renders nothing when `message` is falsy.
// `prefix` is prepended verbatim when provided.
export default function ErrorText({ message, prefix, className = '' }) {
  if (!message) return null
  return (
    <p className={`text-error${className ? ` ${className}` : ''}`}>
      {prefix}{message}
    </p>
  )
}
