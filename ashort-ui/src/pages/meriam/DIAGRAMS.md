# Problem + diagram framework (Meriam sections)

Shell: `meriam/Meriam.jsx` is book-agnostic. A section is `<Meriam base list title subtitle/>`
where `list` is an array of chapters. To add a book (e.g. Calculus): create `pages/<book>/data/chapters.js`
with the same shape and a 10-line wrapper like `dynmeriam/Dynamic.jsx`, then add a route.

## Problem shape
{ id, label ('7/4'), title, difficulty, statement: [lines], ask, diagram?, answer? }
answer: { type:'single', value, tol, unit, label, hint } or { type:'resultant', ... }.
Use the book's own problem text/numbers (resources/*.pdf; `pdftotext -layout`); answers are at the back.

## Diagram kinds (problem.diagram)
- Static scene: PlateCanvas data (solids, lines, arrows, dots, labels, supports, ground, springs, dims, arcs, circles, shapes). Put in `data/diagrams.js` keyed by problem id.
- Animated scene: `diagrams/animated.js`, keyed by problem id:
  `{ params: [{key,label,min,max,value,step,unit}], build: (p) => sceneData }`
  `build` is a pure function of slider values returning the same PlateCanvas data. The first param is
  played by the Play button; every param gets a slider. chapters.js attaches it automatically.
- Helpers (`diagrams/helpers.js`): pol, rect, arcPts, polyline, arrowFrom, arrowTo, blockOnIncline, rectWithCap.
  Coordinates are figure units, angles degrees CCW from +x, y up.

## Recipe for a new animated diagram
1. Pick the free variable (angle, distance, time) -> a param.
2. Write the geometry as functions of it (use `pol`).
3. Return lines/arrows/dots/arcs positioned from that geometry; keep `view` fixed so the figure doesn't rescale.
