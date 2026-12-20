import test from 'node:test';
import assert from 'node:assert/strict';
import { renderMarkdown } from './markdown.js';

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
  assert.match(html, /<del>gone<\/del>/);
  assert.match(html, /<code>code<\/code>/);
});

test('renders links only for http(s)', () => {
  const html = renderMarkdown('[ok](https://x.test) [bad](javascript:alert(1))');
  assert.match(html, /href="https:\/\/x\.test"/);
  assert.ok(!html.includes('href="javascript:'));
});

test('renders lists', () => {
  const html = renderMarkdown('- a\n- b\n\n1. x\n2. y');
  assert.match(html, /<ul>/);
  assert.match(html, /<li>a<\/li>/);
  assert.match(html, /<ol>/);
});

test('renders fenced code escaped', () => {
  const html = renderMarkdown('```\n<b>&</b>\n```');
  assert.match(html, /&lt;b&gt;&amp;&lt;\/b&gt;/);
  assert.ok(!html.includes('<b>'));
});

test('renders blockquote and hr', () => {
  const html = renderMarkdown('> quote\n\n---');
  assert.match(html, /<blockquote>/);
  assert.match(html, /<hr\s*\/?>/);
});
