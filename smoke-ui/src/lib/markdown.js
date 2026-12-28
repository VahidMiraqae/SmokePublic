// Two markdown renderers, because two jobs need two different guarantees.
//
// renderMarkdown — markdown-it (CommonMark + GFM) to HTML, for the preview pane.
// Supports tables, nested lists, task lists, blockquotes, fenced code, reference
// links and autolinks. Raw HTML in the document is escaped (html: false), so
// content can never inject markup or scripts. Links are restricted to http(s)
// and mailto; anything else renders as literal text.
//
// parseMarkdown / parseInline — the part of Markdown the remote agent writes, as plain
// data: parseMarkdown gives blocks, parseInline the pieces of a line. Nothing here is
// HTML, so a message can never bring markup of its own into the page.

import MarkdownIt from 'markdown-it'

const md = new MarkdownIt({
  html: false, // escape raw HTML instead of passing it through
  linkify: true, // bare URLs become links
  breaks: false,
})

// v15 reads validateLink as an instance method, not a constructor option.
// Only http(s) and mailto survive; javascript:, data:, file: etc. render as text.
md.validateLink = (url) => /^(https?:|mailto:)/i.test(url)

// Links open in a new tab and cannot reach back into the app window.
const defaultLinkOpen = md.renderer.rules.link_open || ((tokens, idx, options, _env, self) => self.renderToken(tokens, idx, options))
md.renderer.rules.link_open = (tokens, idx, options, env, self) => {
  tokens[idx].attrPush(['target', '_blank'])
  tokens[idx].attrPush(['rel', 'noopener noreferrer'])
  return defaultLinkOpen(tokens, idx, options, env, self)
}

// Task lists ("- [ ]" / "- [x]"): markdown-it renders the marker as literal text,
// so turn it into a disabled checkbox in the list item.
const taskRe = /(<li>(?:\s*<p>)?)\[([ xX])\]\s*/g

export function renderMarkdown(source) {
  const html = md.render(String(source ?? ''))
  return html.replace(taskRe, (_m, open, mark) => {
    const checked = mark.toLowerCase() === 'x' ? ' checked' : ''
    return `${open}<input type="checkbox" disabled${checked} /> `
  })
}

const FENCE = /^\s*(```|~~~)/
const HEADING = /^(#{1,6})\s+(.*)$/
const ITEM = /^(\s*)(?:([-*+])|(\d+)[.)])\s+(.*)$/
const QUOTE = /^\s*>\s?(.*)$/
const TABLE_RULE = /^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$/

const cells = (line) => line.trim().replace(/^\||\|$/g, '').split(/(?<!\\)\|/).map((c) => c.trim().replace(/\\\|/g, '|'))

export function parseMarkdown(source) {
  const lines = String(source ?? '').replace(/\r\n?/g, '\n').split('\n')
  const blocks = []
  let paragraph = null
  const add = (block) => { paragraph = null; blocks.push(block) }

  for (let i = 0; i < lines.length; i++) {
    const line = lines[i]
    const last = blocks.at(-1)
    let m
    if ((m = FENCE.exec(line))) {
      const code = []
      while (++i < lines.length && !lines[i].trim().startsWith(m[1])) code.push(lines[i])
      add({ type: 'code', text: code.join('\n') })
    } else if (!line.trim()) {
      paragraph = null
    } else if ((m = HEADING.exec(line))) {
      add({ type: 'heading', level: m[1].length, text: m[2] })
    } else if (line.includes('|') && lines[i + 1]?.includes('|') && TABLE_RULE.test(lines[i + 1])) {
      const table = { type: 'table', head: cells(line), rows: [] }
      i++
      while (lines[i + 1]?.includes('|')) table.rows.push(cells(lines[++i]))
      add(table)
    } else if ((m = ITEM.exec(line))) {
      const ordered = m[3] !== undefined
      const item = { depth: Math.min(Math.floor(m[1].replace(/\t/g, '  ').length / 2), 4), marker: ordered ? `${m[3]}.` : '•', text: m[4] }
      if (last?.type === 'list') { paragraph = null; last.items.push(item) } else add({ type: 'list', items: [item] })
    } else if ((m = QUOTE.exec(line))) {
      if (last?.type === 'quote' && lines[i - 1]?.trim()) last.text += `\n${m[1]}`
      else add({ type: 'quote', text: m[1] })
    } else if (paragraph) {
      paragraph.text += `\n${line}`
    } else if (last?.type === 'list' && /^\s+/.test(line)) {
      last.items.at(-1).text += `\n${line.trim()}`
    } else {
      add({ type: 'paragraph', text: line })
      paragraph = blocks.at(-1)
    }
  }
  return blocks
}

// Italic needs a star at a word's edge on both sides, so `2 * 3 * 4` and `*.cs` stay as they are.
const INLINE = /`([^`\n]+)`|\*\*(.+?)\*\*|(?<![\w*])\*(?![\s*])((?:`[^`\n]+`|[^*`\n])+)(?<!\s)\*(?![\w*])|\[([^\]\n]+)\]\((https?:\/\/[^\s)]+)\)|(https?:\/\/[^\s<>)\]]*[^\s<>)\].,;:!?])/g

export function parseInline(source) {
  const text = String(source ?? '')
  const parts = []
  let from = 0
  for (const m of text.matchAll(INLINE)) {
    if (m.index > from) parts.push({ type: 'text', text: text.slice(from, m.index) })
    if (m[1] !== undefined) parts.push({ type: 'code', text: m[1] })
    else if (m[2] !== undefined) parts.push({ type: 'bold', text: m[2] })
    else if (m[3] !== undefined) parts.push({ type: 'italic', text: m[3] })
    else parts.push({ type: 'link', text: m[4] ?? m[6], href: m[5] ?? m[6] })
    from = m.index + m[0].length
  }
  if (from < text.length) parts.push({ type: 'text', text: text.slice(from) })
  return parts
}