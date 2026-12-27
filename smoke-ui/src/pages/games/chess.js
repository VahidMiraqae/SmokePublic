// Moves and positions in UCI/FEN. Upper case is white, lower case is black.

/** Index 0 is a8 and index 63 is h1, the order in which FEN lists them. */
export function readBoard(fen) {
  return [...fen.split(' ')[0].replaceAll('/', '')].flatMap((c) => (/\d/.test(c) ? Array(Number(c)).fill(null) : [c]))
}

export const squareName = (index) => 'abcdefgh'[index % 8] + (8 - Math.floor(index / 8))
export const colorOf = (piece) => (piece === piece.toUpperCase() ? 'white' : 'black')

const NAMES = { p: 'pawn', n: 'knight', b: 'bishop', r: 'rook', q: 'queen', k: 'king' }
export const pieceName = (piece) => `${colorOf(piece)} ${NAMES[piece.toLowerCase()]}`

const VALUES = { p: 1, n: 3, b: 3, r: 5, q: 9 }
const START = { q: 1, r: 2, b: 2, n: 2, p: 8 }

/** What `color` has captured, and how many points of material it is ahead. */
export function captured(fen, color) {
  const pieces = readBoard(fen).filter((p) => p !== null)
  const count = (piece, side) => pieces.filter((p) => p.toLowerCase() === piece && colorOf(p) === side).length
  const other = color === 'white' ? 'black' : 'white'
  const taken = []
  let lead = 0
  for (const [piece, start] of Object.entries(START)) {
    for (let i = count(piece, other); i < start; i++) taken.push(other === 'white' ? piece.toUpperCase() : piece)
    lead += (count(piece, color) - count(piece, other)) * VALUES[piece]
  }
  return { taken, lead }
}
