// Both renderers in lib/markdown.js are covered here: renderMarkdown (HTML for the
// preview pane) and parseMarkdown / parseInline (plain data for agent messages).
import test from 'node:test';
import assert from 'node:assert/strict';
import { renderMarkdown, parseInline, parseMarkdown } from './markdown.js';

test('escapes html and renders headings', () => {
  const html = renderMarkdown('# Title\n<script>alert(1)</script>');
  assert.match(html, /<h1>Title<\/h1>/);
  assert.ok(!html.includes('<script>'));
  assert.match(html, /&lt;script&gt;/);
});

test('renders inline formatting', () => {
  const html = renderMarkdown('**bold** *em* ~~gone~~ `code`');
  assert.match(html, /<strong>bold<\/strong>/);
  assert.match(html, /<em>em<\/em>/);
  assert.match(html, /<(s|del)>gone<\/(s|del)>/);
  assert.match(html, /<code>code<\/code>/);
});

test('renders GFM tables with alignment', () => {
  const html = renderMarkdown('| A | B |\n|:--|--:|\n| 1 | 2 |\n| `c` | d |');
  assert.match(html, /<table>/);
  assert.match(html, /<thead>/);
  assert.match(html, /<th style="text-align:left">A<\/th>/);
  assert.match(html, /<th style="text-align:right">B<\/th>/);
  assert.match(html, /<tbody>/);
  assert.match(html, /<td[^>]*>1<\/td>/);
  assert.match(html, /<td[^>]*><code>c<\/code><\/td>/);
});

test('renders nested lists', () => {
  const html = renderMarkdown('- a\n  - b\n    - c\n- d');
  assert.match(html, /<ul>\s*<li>a\s*<ul>/);
  assert.match(html, /<li>d<\/li>/);
});

test('renders blockquote containing a list', () => {
  const html = renderMarkdown('> quote\n> - item1\n> - item2');
  assert.match(html, /<blockquote>/);
  assert.match(html, /<li>item1<\/li>/);
});

test('renders fenced code escaped with language class', () => {
  const html = renderMarkdown('```js\n<b>&</b>\n```');
  assert.match(html, /language-js/);
  assert.match(html, /&lt;b&gt;&amp;&lt;\/b&gt;/);
  assert.ok(!html.includes('<b>'));
});

test('renders task lists as disabled checkboxes (tight)', () => {
  const html = renderMarkdown('- [ ] todo\n- [x] done');
  assert.match(html, /<input type="checkbox" disabled\s*\/> todo/);
  assert.match(html, /<input type="checkbox" disabled checked\s*\/> done/);
});

test('renders task lists in loose lists', () => {
  const html = renderMarkdown('- [ ] one\n\n- [x] two');
  assert.match(html, /<li>\s*<p><input type="checkbox" disabled\s*\/> one/);
  assert.match(html, /<li>\s*<p><input type="checkbox" disabled checked\s*\/> two/);
});

test('renders nested task lists', () => {
  const html = renderMarkdown('- outer\n  - [x] inner');
  assert.match(html, /<ul>/);
  assert.match(html, /<input type="checkbox" disabled checked\s*\/> inner/);
});

test('allows http(s) and mailto links, opens in new tab', () => {
  const html = renderMarkdown('[ok](https://x.test) [mail](mailto:a@b.c)');
  assert.match(html, /<a href="https:\/\/x\.test" target="_blank" rel="noopener noreferrer">ok<\/a>/);
  assert.match(html, /<a href="mailto:a@b\.c" target="_blank" rel="noopener noreferrer">mail<\/a>/);
});

test('blocks unsafe link protocols', () => {
  for (const url of ['javascript:alert(1)', 'data:text/html,<script>1</script>', 'file:///c:/x', 'vbscript:x']) {
    const html = renderMarkdown(`[bad](${url})`);
    assert.ok(!html.includes('href='), `${url} must not become a link`);
  }
});

test('blocks unsafe images and relative paths', () => {
  assert.ok(!renderMarkdown('![x](javascript:alert(1))').includes('<img'));
  assert.ok(!renderMarkdown('![x](data:text/html;base64,AAA)').includes('<img'));
  // Relative paths are not allowed either (no base URL to resolve against).
  assert.ok(!renderMarkdown('[rel](./relative.md)').includes('href="./relative.md"'));
});

test('reference links follow the same policy', () => {
  const html = renderMarkdown('[ref][id]\n\n[id]: https://x.test');
  assert.match(html, /<a href="https:\/\/x\.test"[^>]*>ref<\/a>/);
  const bad = renderMarkdown('[ref][id]\n\n[id]: javascript:alert(1)');
  assert.ok(!bad.includes('href='));
});

test('escapes entities and raw html attributes', () => {
  const html = renderMarkdown('<img src=x onerror=alert(1)> &amp;');
  assert.ok(!html.includes('<img'));
  assert.match(html, /&lt;img/);
});

test('renders autolinks safely', () => {
  const html = renderMarkdown('see https://x.test/a?b=1&c=2');
  assert.match(html, /<a href="https:\/\/x\.test\/a\?b=1&amp;c=2"/);
});

test('renders hr and paragraphs', () => {
  const html = renderMarkdown('> quote\n\n---\n\npara one\npara two');
  assert.match(html, /<blockquote>/);
  assert.match(html, /<hr\s*\/?>/);
  // Soft breaks inside a paragraph stay as newlines (breaks: false).
  assert.match(html, /<p>para one\npara two<\/p>/);
});

test('handles empty and null input', () => {
  assert.equal(renderMarkdown(''), '');
  assert.equal(renderMarkdown(null), '');
  assert.equal(renderMarkdown(undefined), '');
});

test('splits a message into blocks', () => {
  const blocks = parseMarkdown('# Done\nFirst line\nsecond line\n\n- one\n  - two\n1. three\n\n```sql\nselect 1\n\n-- # not a heading\n```\n> quoted')
  assert.deepEqual(blocks.map((b) => b.type), ['heading', 'paragraph', 'list', 'code', 'quote'])
  assert.equal(blocks[1].text, 'First line\nsecond line')
  assert.deepEqual(blocks[2].items.map((i) => [i.depth, i.marker, i.text]), [[0, '•', 'one'], [1, '•', 'two'], [0, '1.', 'three']])
  assert.equal(blocks[3].text, 'select 1\n\n-- # not a heading')
})

test('reads a table and leaves a lone pipe alone', () => {
  const [table] = parseMarkdown('| File | State |\n|---|---|\n| a.cs | new |\n| b \\| c | gone |')
  assert.deepEqual(table, { type: 'table', head: ['File', 'State'], rows: [['a.cs', 'new'], ['b | c', 'gone']] })
  assert.equal(parseMarkdown('a | b\nplain')[0].type, 'paragraph')
})

test('an unfinished code block takes the rest and ends', () => {
  assert.deepEqual(parseMarkdown('```\nx'), [{ type: 'code', text: 'x' }])
  assert.deepEqual(parseMarkdown(''), [])
  assert.deepEqual(parseMarkdown(undefined), [])
})

test('italic text is read, stars that are not markup stay', () => {
  assert.deepEqual(parseInline('1. *`a: true` skips it.* Then'), [
    { type: 'text', text: '1. ' }, { type: 'italic', text: '`a: true` skips it.' }, { type: 'text', text: ' Then' }])
  for (const plain of ['2 * 3 * 4', 'sp/*.PRC and *.VIW', 'a*b*c', 'SELECT * FROM t, u.*']) {
    assert.deepEqual(parseInline(plain), [{ type: 'text', text: plain }])
  }
  assert.deepEqual(parseInline('**bold** *it*').map((p) => p.type), ['bold', 'text', 'italic'])
})

test('only web addresses become links', () => {
  assert.deepEqual(parseInline('see [MR](https://x.y/1) or `a**b` **bold** https://x.y/2.'), [
    { type: 'text', text: 'see ' }, { type: 'link', text: 'MR', href: 'https://x.y/1' }, { type: 'text', text: ' or ' },
    { type: 'code', text: 'a**b' }, { type: 'text', text: ' ' }, { type: 'bold', text: 'bold' }, { type: 'text', text: ' ' },
    { type: 'link', text: 'https://x.y/2', href: 'https://x.y/2' }, { type: 'text', text: '.' }])
  assert.ok(parseInline('[x](javascript:alert(1)) <img src=x>').every((p) => p.type === 'text'))
})