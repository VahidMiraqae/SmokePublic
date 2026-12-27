import { useCallback } from 'react'
import { useToast } from '../components/Toast.jsx'

// copy(text, 'Card number') puts the text on the clipboard and says so, or says why it could not.
export function useCopy() {
  const toast = useToast()
  return useCallback(async (text, what) => {
    try {
      // Only a page on this computer (or https) gets a clipboard; the LAN view has none.
      if (!navigator.clipboard) throw new Error('the browser allows it only on this computer')
      await navigator.clipboard.writeText(text)
      toast(what ? `${what} copied` : 'Copied', 'success')
    } catch (e) {
      toast(`Copy failed: ${e.message}`, 'error')
    }
  }, [toast])
}
