// DXF writer for gear profiles: ASCII DXF in the AutoCAD R12 layout, which SolidWorks,
// Fusion, Inventor, AutoCAD, FreeCAD and LibreCAD all read. Units are millimetres.
// Each gear is one closed POLYLINE (the tooth outline) plus CIRCLE entities for the
// bore and, when asked for, the pitch, base, tip and root circles.

// One gear placed in the drawing: outline turned by rot (rad) and moved by dx along x.
export function gearBody(g, { prefix, dx = 0, rot = 0, reference = false }) {
  const c = Math.cos(rot)
  const s = Math.sin(rot)
  const outline = g.outline.map((q) => ({ x: dx + q.x * c - q.y * s, y: q.x * s + q.y * c }))
  const circle = (layer, r) => ({ layer, x: dx, y: 0, r })
  const circles = []
  if (g.p.bore > 0) circles.push(circle(`${prefix}_BORE`, g.p.bore / 2))
  if (reference) {
    circles.push(circle(`${prefix}_PITCH`, g.r))
    circles.push(circle(`${prefix}_BASE`, g.rb))
    circles.push(circle(`${prefix}_TIP`, g.ra))
    circles.push(circle(`${prefix}_ROOT`, g.rf))
  }
  return { layer: `${prefix}_OUTLINE`, outline, circles }
}

// Serialises gear bodies as one DXF document.
export function buildDxf(bodies) {
  const layers = ['0']
  for (const b of bodies) {
    layers.push(b.layer, ...b.circles.map((c) => c.layer))
  }
  const names = [...new Set(layers)]

  const out = []
  const put = (code, value) => out.push(String(code), String(value))
  const num = (v) => v.toFixed(6)

  // HEADER: units are millimetres
  put(0, 'SECTION')
  put(2, 'HEADER')
  put(9, '$ACADVER')
  put(1, 'AC1009')
  put(9, '$INSUNITS')
  put(70, 4)
  put(0, 'ENDSEC')

  // TABLES: one layer per outline, bore and reference circle
  put(0, 'SECTION')
  put(2, 'TABLES')
  put(0, 'TABLE')
  put(2, 'LAYER')
  put(70, names.length)
  for (const name of names) {
    put(0, 'LAYER')
    put(2, name)
    put(70, 0)
    put(62, 7)
    put(6, 'CONTINUOUS')
  }
  put(0, 'ENDTAB')
  put(0, 'ENDSEC')

  // ENTITIES
  put(0, 'SECTION')
  put(2, 'ENTITIES')
  for (const b of bodies) {
    // closed polyline (flag 1) through the tooth outline
    put(0, 'POLYLINE')
    put(8, b.layer)
    put(66, 1)
    put(10, 0)
    put(20, 0)
    put(30, 0)
    put(70, 1)
    for (const q of b.outline) {
      put(0, 'VERTEX')
      put(8, b.layer)
      put(10, num(q.x))
      put(20, num(q.y))
      put(30, 0)
    }
    put(0, 'SEQEND')
    put(8, b.layer)
    for (const c of b.circles) {
      put(0, 'CIRCLE')
      put(8, c.layer)
      put(10, num(c.x))
      put(20, num(c.y))
      put(30, 0)
      put(40, num(c.r))
    }
  }
  put(0, 'ENDSEC')
  put(0, 'EOF')
  return out.join('\r\n') + '\r\n'
}
