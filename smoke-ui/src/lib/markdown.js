// Markdown renderer for the preview pane, built on markdown-it (CommonMark + GFM).
// Supports tables, nested lists, task lists, blockquotes, fenced code, reference
// links and autolinks. Raw HTML in the document is escaped (html: false), so
// content can never inject markup or scripts. Links are restricted to http(s)
// and mailto; anything else renders as literal text.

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