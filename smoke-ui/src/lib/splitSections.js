// Sections that were split into several. A saved list of section keys (hidden, favorites) may still name the old one, which
// then stands for all of its parts.
const SPLIT = { games: ['chess', 'battleship', 'connectfour'] }

export const splitSections = (keys) => [...new Set(keys.flatMap((key) => SPLIT[key] ?? [key]))]
