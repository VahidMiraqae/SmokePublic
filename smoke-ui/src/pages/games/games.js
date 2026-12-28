import { BattleScreen } from './BattleScreen.jsx'
import { ChessScreen } from './ChessScreen.jsx'
import { FourScreen } from './FourScreen.jsx'

// The games played through the games hub. Each is a section of its own; GamePage.jsx draws all of them, and what differs
// is only listed here. Minesweeper has its own page, made of the same parts (GameShell, SoloSetup, GameSide, Lobby).
//   solo, lan  the fields of the hub's state that hold the game against the computer and the one on the network
//   hub        prefix of the hub methods for the game against the computer (SoloMove, BattleShoot, FourDrop)
//   first      the choice of who goes first, or null when the game decides ("white" always means: the player goes first)
//   rematch    who goes first in the next game, and how the button says it
const ABOUT = 'Against the computer, or another player on your network.'
const opposite = (color) => (color === 'white' ? 'black' : 'white')

export const GAMES = {
  chess: {
    key: 'chess', name: 'Chess', path: '/chess', about: ABOUT, Screen: ChessScreen, solo: 'solo', lan: 'lan', hub: 'Solo',
    first: { label: 'Your colour', white: 'White', black: 'Black' },
    isOver: (game) => game.result !== null,
    rematch: (game) => ({ first: opposite(game.myColor), suffix: ` as ${opposite(game.myColor)}` }),
  },
  battleship: {
    key: 'battleship', name: 'Battleship', path: '/battleship', about: ABOUT, Screen: BattleScreen, solo: 'soloBattle', lan: 'lanBattle', hub: 'Battle',
    first: null,
    isOver: (game) => game.reason !== null,
    rematch: (game) => ({ first: game.won ? 'black' : 'white', suffix: '' }),
  },
  connectfour: {
    key: 'connectfour', name: 'Connect Four', path: '/connectfour', about: ABOUT, Screen: FourScreen, solo: 'soloFour', lan: 'lanFour', hub: 'Four',
    first: { label: 'Who starts', white: 'You', black: 'Opponent' },
    isOver: (game) => game.reason !== null,
    rematch: (game) => (game.playsFirst ? { first: 'black', suffix: ', they start' } : { first: 'white', suffix: ', you start' }),
  },
}

export const firstOptions = ({ first }) => [
  { value: 'random', label: 'Random' }, { value: 'white', label: first.white }, { value: 'black', label: first.black },
]

export const LEVELS = ['Easy', 'Medium', 'Hard'].map((value) => ({ value, label: value }))
