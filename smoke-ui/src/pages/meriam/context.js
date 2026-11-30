import { createContext, useContext } from 'react'

// Base path and chapter list of the Meriam shell in use (Static or Dynamic), so the
// shared chapter pages can serve either book.
export const MeriamContext = createContext({ base: '/meriam', chapters: [] })
export const useMeriam = () => useContext(MeriamContext)
