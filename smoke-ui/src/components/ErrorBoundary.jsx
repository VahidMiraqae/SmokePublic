import { Component } from 'react'
import EmptyState from './EmptyState.jsx'

// A page chunk whose file is gone: Smoke was updated while this window stayed open, so the page has to load again.
const isMissingChunk = (e) => /dynamically imported module|Importing a module script failed|Unable to preload/i.test(e?.message ?? '')

// Keeps a page that throws from taking the whole app with it: the sidebar stays and the other pages still open.
// `resetKey` (the route) clears the error when the user goes somewhere else.
export default class ErrorBoundary extends Component {
  state = { error: null }

  static getDerivedStateFromError(error) {
    return { error }
  }

  componentDidCatch(error, info) {
    console.error('A page failed to render.', error, info.componentStack)
  }

  componentDidUpdate(before) {
    if (this.state.error && before.resetKey !== this.props.resetKey) this.setState({ error: null })
  }

  render() {
    const { error } = this.state
    if (!error) return this.props.children
    return isMissingChunk(error)
      ? <EmptyState tone="error" title="Smoke was updated" action={<button className="btn btn-primary" onClick={() => location.reload()}>Reload</button>}>
        Reload this window to use the new version.
      </EmptyState>
      : <EmptyState tone="error" title="This page stopped working" action={<button className="btn btn-primary" onClick={() => this.setState({ error: null })}>Try again</button>}>
        {error.message || 'An unexpected error happened.'} The other pages still work.
      </EmptyState>
  }
}
