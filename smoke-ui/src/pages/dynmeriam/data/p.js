// Problem constructor shared by data/extra/chN.js. Same shape as the Static Meriam problems.
// P(ch, n, title, statement[], ask, value, tol, unit, label, hint) -> problem with id `d{ch}-{n}` (label 'ch/n').
export const P = (ch, n, title, statement, ask, value, tol, unit, label, hint) => ({
  id: `d${ch}-${n}`,
  label: `${ch}/${n}`,
  title,
  difficulty: 'Hard',
  statement,
  ask,
  answer: { type: 'single', value, tol, unit, label, hint },
})
