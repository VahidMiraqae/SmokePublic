// Parses a bash curl command into { method, url, headers: [{k,v}], body }.
// Returns null when the text is not a curl command.

function tokenize(s) {
  s = s.replace(/\\\r?\n/g, ' ')
  const out = []
  let i = 0
  while (i < s.length) {
    while (i < s.length && /\s/.test(s[i])) i++
    if (i >= s.length) break
    let tok = ''
    while (i < s.length && !/\s/.test(s[i])) {
      const c = s[i]
      if (c === "'") {
        const end = s.indexOf("'", i + 1)
        tok += s.slice(i + 1, end < 0 ? s.length : end)
        i = end < 0 ? s.length : end + 1
      } else if (c === '$' && s[i + 1] === "'") {
        i += 2
        while (i < s.length && s[i] !== "'") {
          if (s[i] === '\\' && i + 1 < s.length) {
            const n = s[++i]
            tok += n === 'n' ? '\n' : n === 't' ? '\t' : n === 'r' ? '\r' : n
          } else tok += s[i]
          i++
        }
        i++
      } else if (c === '"') {
        i++
        while (i < s.length && s[i] !== '"') {
          if (s[i] === '\\' && '"\\$`'.includes(s[i + 1])) i++
          tok += s[i++]
        }
        i++
      } else if (c === '\\' && i + 1 < s.length) {
        tok += s[i + 1]; i += 2
      } else { tok += c; i++ }
    }
    out.push(tok)
  }
  return out
}

export function parseCurl(text) {
  if (!/^\s*curl\b/.test(text)) return null
  const t = tokenize(text.trim()).slice(1)
  let method = null
  let url = ''
  let body = null
  let getMode = false
  const headers = []
  const addHeader = (h) => {
    const i = h.indexOf(':')
    if (i > 0) headers.push({ k: h.slice(0, i).trim(), v: h.slice(i + 1).trim() })
  }
  for (let i = 0; i < t.length; i++) {
    let a = t[i]
    let val = null
    const eq = a.startsWith('--') ? a.indexOf('=') : -1
    if (eq > 0) { val = a.slice(eq + 1); a = a.slice(0, eq) }
    const next = () => (val !== null ? val : t[++i])
    switch (a) {
      case '-X': case '--request': method = next().toUpperCase(); break
      case '-H': case '--header': addHeader(next()); break
      case '-b': case '--cookie': headers.push({ k: 'Cookie', v: next() }); break
      case '-A': case '--user-agent': headers.push({ k: 'User-Agent', v: next() }); break
      case '-e': case '--referer': headers.push({ k: 'Referer', v: next() }); break
      case '-u': case '--user': headers.push({ k: 'Authorization', v: `Basic ${btoa(next())}` }); break
      case '-d': case '--data': case '--data-raw': case '--data-binary': case '--data-ascii': case '--data-urlencode':
        body = body === null ? next() : `${body}&${next()}`; break
      case '-G': case '--get': getMode = true; break
      case '--url': url = next(); break
      case '-o': case '--output': case '-m': case '--max-time': case '--connect-timeout': case '-w': case '--write-out': case '-x': case '--proxy':
        next(); break
      default:
        if (!a.startsWith('-') && !url) url = a
    }
  }
  if (getMode && body) { url += (url.includes('?') ? '&' : '?') + body; body = null }
  if (!method) method = body !== null ? 'POST' : 'GET'
  if (body !== null && !headers.some((h) => h.k.toLowerCase() === 'content-type')) {
    headers.push({ k: 'Content-Type', v: 'application/x-www-form-urlencoded' })
  }
  return { method, url, headers: headers.length ? headers : [{ k: '', v: '' }], body: body || '' }
}
