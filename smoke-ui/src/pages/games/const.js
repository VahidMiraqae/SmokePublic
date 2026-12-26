// The runtime values the games share. In the source these came from types.ts; the rest of that
// file was TypeScript interfaces, which the port drops because the backend sends plain JSON.

export const GAME_NAMES = { chess: 'Chess', battleship: 'Battleship', connectfour: 'Connect Four' }
export const GAME_KINDS = ['chess', 'battleship', 'connectfour']
export const COLORS = ['random', 'white', 'black']
export const LEVELS = ['Easy', 'Medium', 'Hard']
