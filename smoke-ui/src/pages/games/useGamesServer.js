import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import { useCallback, useEffect, useRef, useState } from 'react'

// Live state from the Smoke backend on this computer, plus a way to call it.
// The hub pushes one complete AppState as the `state` event; every action is a hub method that
// answers with an error string or null.
export function useGamesServer() {
  const [state, setState] = useState(null)
  const [connected, setConnected] = useState(false)
  const [message, setMessage] = useState(null)
  const [error, setError] = useState('')
  const connection = useRef(null)
  const lastNotice = useRef(null)

  useEffect(() => {
    const hub = new HubConnectionBuilder()
      .withUrl('/hub')
      .withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 2000 })
      .configureLogging(LogLevel.Error)
      .build()
    connection.current = hub
    let stopped = false

    hub.on('state', (next) => {
      const id = next.notice?.id ?? 0
      // Notices from before this page was opened are old news.
      if (lastNotice.current !== null && id > lastNotice.current && next.notice) setMessage(next.notice.text)
      lastNotice.current = id
      setState(next)
    })
    hub.onreconnecting(() => {
      // A restarted backend numbers its notices from the beginning.
      lastNotice.current = null
      setConnected(false)
    })
    hub.onreconnected(() => setConnected(true))

    const start = async () => {
      while (!stopped) {
        try {
          await hub.start()
          if (!stopped) setConnected(true)
          return
        } catch {
          if (!stopped) setError('Smoke is not responding. Trying again…')
          await new Promise((resolve) => setTimeout(resolve, 2000))
        }
      }
    }
    const started = start()
    return () => {
      stopped = true
      void started.then(() => hub.stop())
    }
  }, [])

  useEffect(() => {
    if (!message) return
    const timer = setTimeout(() => setMessage(null), 6000)
    return () => clearTimeout(timer)
  }, [message])

  // Resolves true when the call went through; a refusal or a failure is shown as the message.
  const call = useCallback(async (method, ...args) => {
    const hub = connection.current
    if (hub?.state !== HubConnectionState.Connected) return false
    try {
      const error = await hub.invoke(method, ...args)
      if (error) setMessage(error)
      return !error
    } catch {
      setMessage('Smoke did not respond.')
      return false
    }
  }, [])

  return { state, connected, error, message, dismiss: () => setMessage(null), call }
}
