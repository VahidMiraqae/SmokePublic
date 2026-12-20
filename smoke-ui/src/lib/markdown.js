// Small, dependency-free Markdown renderer for the preview pane.
// Supports headings, emphasis, inline code, links, lists, blockquotes, fenced code,
// horizontal rules and paragraphs. Everything is HTML-escaped first, so document
// content can never inject markup or scripts.

const escapeHtml = (s) =>
  s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')

// Inline spans. Input is already escaped; only tags produced here are allowed.
function inline(text) {
  return escapeHtml(text)
    .replace(/`([^`]+)`/g, '<code>$1</code>')
    .replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>')
    .replace(/\*([^*]+)\*/g, '<em>$1</em>')
    .replace(/~~([^~]+)~~/g, '<del>$1</del>')
    // [label](url): http(s) links only, so the preview cannot carry javascript: URLs.
    .replace(/\[([^\]]+)\]\(([^)\s]+)\)/g, (m, label, url) =>
      /^https?:\/\//i.test(url)
        ? `<a href="${url}" target="_blank" rel="noopener noreferrer">${label}</a>`
        : m)
}

// One list item line: "- text", "* text", "+ text" or "1. text".
const bulletRe = /^(\s*)([-*+]|\d+\.)\s+(.*)$/

export function renderMarkdown(source) {
  const lines = String(source ?? '').split(/\r\n|\r|\n/)
  const out = []
  let i = 0
  let para = []

  const flushPara = () => {
    if (para.length) {
      out.push(`<p>${inline(para.join(' '))}</p>`)
      para = []
    }
  }

  while (i < lines.length) {
    const line = lines[i]

    // Fenced code block.
    const fence = line.match(/^\s*(```|~~~)(.*)$/)
    if (fence) {
      flushPara()
      const marker = fence[1]
      const lang = fence[2].trim()
      const body = []
      i++
      while (i < lines.length && !lines[i].trim().startsWith(marker)) {
        body.push(lines[i])
        i++
      }
      i++ // closing fence (or end of input)
      out.push(`<pre${lang ? ` data-lang="${escapeHtml(lang)}"` : ''}><code>${escapeHtml(body.join('\n'))}</code></pre>`)
      continue
    }

    // Horizontal rule.
    if (/^\s*([-*_])\s*(\1\s*){2,}$/.test(line)) {
      flushPara()
      out.push('<hr />')
      i++
      continue
    }

    // Heading (# .. ######).
    const heading = line.match(/^\s{0,3}#{1,6}\s+(.*)$/)
    if (heading) {
      flushPara()
      const level = heading[0].trimStart().match(/^#{1,6}/)[0].length
      out.push(`<h${level}>${inline(heading[1].trim())}</h${level}>`)
      i++
      continue
    }

    // Blockquote: consecutive "> " lines.
    if (/^\s{0,3}>\s?/.test(line)) {
      flushPara()
      const body = []
      while (i < lines.length && /^\s{0,3}>\s?/.test(lines[i])) {
        body.push(lines[i].replace(/^\s{0,3}>\s?/, ''))
        i++
      }
      out.push(`<blockquote>${renderMarkdown(body.join('\n'))}</blockquote>`)
      continue
    }

    // List (one level deep; nested items are rendered as plain text).
    if (bulletRe.test(line)) {
      flushPara()
      const ordered = /^\s*\d+\./.test(line)
      const items = []
      while (i < lines.length && bulletRe.test(lines[i])) {
        const m = lines[i].match(bulletRe)
        items.push(`<li>${inline(m[3])}</li>`)
        i++
      }
      out.push(ordered ? `<ol>${items.join('')}</ol>` : `<ul>${items.join('')}</ul>`)
      continue
    }

    // Blank line ends a paragraph.
    if (line.trim() === '') {
      flushPara()
      i++
      continue
    }

    para.push(line.trim())
    i++
  }
  flushPara()
  return out.join('\n')
}