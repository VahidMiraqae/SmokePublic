// Battleship and Connect Four geometry. Cells run row by row from 0 (A1) to 99 (J10).

export const SIZE = 10
export const LENGTHS = [5, 4, 3, 3, 2]

export const cellName = (cell) => 'ABCDEFGHIJ'[cell % SIZE] + (Math.floor(cell / SIZE) + 1)
export const cellsOf = (ship) => Array.from({ length: ship.length }, (_, i) => ship.cell + i * (ship.vertical ? SIZE : 1))
/** The ship that occupies exactly these cells. */
export const shipFrom = (cells) => ({ cell: Math.min(...cells), length: cells.length, vertical: cells.length > 1 && Math.abs(cells[1] - cells[0]) === SIZE })

/** The ship at this column and row, pushed back inside the grid if it sticks out. */
export function placed(ship, column, row) {
  const limit = (value, along) => Math.max(0, Math.min(SIZE - (along ? ship.length : 1), value))
  return { ...ship, cell: limit(row, ship.vertical) * SIZE + limit(column, !ship.vertical) }
}

export function isFree(ship, others) {
  const taken = new Set(others.flatMap(cellsOf))
  return cellsOf(ship).every((cell) => !taken.has(cell))
}

/** Turned by a quarter, at the free place nearest to where it was. */
export function rotated(ship, others) {
  const column = ship.cell % SIZE
  const row = Math.floor(ship.cell / SIZE)
  const turned = { ...ship, vertical: !ship.vertical }
  const options = Array.from({ length: SIZE * SIZE }, (_, cell) => placed(turned, cell % SIZE, Math.floor(cell / SIZE))).filter((s) => isFree(s, others))
  const distance = (s) => Math.abs((s.cell % SIZE) - column) + Math.abs(Math.floor(s.cell / SIZE) - row)
  return options.reduce((best, s) => (distance(s) < distance(best) ? s : best), options[0] ?? ship)
}

export function randomFleet() {
  const fleet = []
  const random = (n) => Math.floor(Math.random() * n)
  for (const length of LENGTHS) {
    let ship
    do ship = placed({ cell: 0, length, vertical: random(2) === 0 }, random(SIZE), random(SIZE))
    while (!isFree(ship, fleet))
    fleet.push(ship)
  }
  return fleet
}

/** Where to draw a ship on the grid. */
export function shipStyle(ship) {
  return {
    left: `${(ship.cell % SIZE) * 10}%`,
    top: `${Math.floor(ship.cell / SIZE) * 10}%`,
    width: `${(ship.vertical ? 1 : ship.length) * 10}%`,
    height: `${(ship.vertical ? ship.length : 1) * 10}%`,
  }
}
