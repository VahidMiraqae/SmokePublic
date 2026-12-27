import test from 'node:test'
import assert from 'node:assert/strict'
import { readdirSync, readFileSync } from 'node:fs'
import { createRequire } from 'node:module'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'

// The build does not notice a name that was never declared; the page only breaks when that line runs. This reads every
// module and lists such names. Babel is already here: the React plugin of Vite brings it.
const require = createRequire(import.meta.url)
const parser = require('@babel/parser')
const traverse = require('@babel/traverse').default

const SRC = fileURLToPath(new URL('..', import.meta.url))

// What the browser provides beyond what Node also has. A new one is added here when a page first uses it.
const BROWSER = new Set(`window document location history localStorage sessionStorage Notification EventSource FileReader
  Image requestAnimationFrame cancelAnimationFrame ResizeObserver IntersectionObserver MutationObserver getComputedStyle
  CustomEvent HTMLElement HTMLInputElement HTMLTextAreaElement Element Node KeyboardEvent DOMParser NodeFilter Path2D
  XMLHttpRequest AudioContext ClipboardItem CSS File innerWidth innerHeight self navigator undefined arguments`.split(/\s+/))

const modules = (dir) => readdirSync(dir, { withFileTypes: true }).flatMap((e) => {
  const path = join(dir, e.name)
  if (e.isDirectory()) return modules(path)
  return /\.jsx?$/.test(e.name) && !e.name.endsWith('.test.js') ? [path] : []
})

test('no module uses a name that is not declared', () => {
  const found = []
  for (const file of modules(SRC)) {
    const ast = parser.parse(readFileSync(file, 'utf8'), { sourceType: 'module', plugins: ['jsx'] })
    traverse(ast, {
      Program(path) {
        for (const [name, node] of Object.entries(path.scope.globals)) {
          if (!BROWSER.has(name) && !(name in globalThis)) found.push(`${file.slice(SRC.length)}:${node.loc.start.line} ${name}`)
        }
      },
    })
  }
  assert.deepEqual(found, [])
})
