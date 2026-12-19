'use strict';
// Run: node --test apps/browser-extension/tests
const test = require('node:test');
const assert = require('node:assert/strict');
const M = require('../extension/lib/page-meta.js');

/** Minimal stand-in for Document: querySelector over a selector → attributes map. */
function fakeDoc(title, elements = {}) {
  return {
    title,
    querySelector(selector) {
      for (const part of selector.split(',').map((s) => s.trim())) {
        if (elements[part]) return { getAttribute: (name) => elements[part][name] ?? null };
      }
      return null;
    },
  };
}

test('collect: prefers meta description, cleans title, derives site name from og:site_name', () => {
  const doc = fakeDoc('(3) Pull requests · acme/repo', {
    'meta[name="description"]': { content: '  Code   review for\n acme  ' },
    'meta[property="og:site_name"]': { content: 'GitHub' },
    'meta[property="og:title"]': { content: 'acme/repo' },
    'link[rel~="icon"]': { href: '/favicon.ico' },
  });
  const meta = M.collect(doc, { href: 'https://github.com/acme/repo/pulls' });
  assert.equal(meta.title, 'Pull requests · acme/repo');
  assert.equal(meta.ogTitle, 'acme/repo');
  assert.equal(meta.siteName, 'GitHub');
  assert.equal(meta.description, 'Code review for acme');
  assert.equal(meta.favicon, 'https://github.com/favicon.ico');
  assert.equal(meta.url, 'https://github.com/acme/repo/pulls');
});

test('collect: falls back to og/twitter description and host-derived names', () => {
  const doc = fakeDoc('   ', { 'meta[name="twitter:description"]': { content: 'From twitter card' } });
  const meta = M.collect(doc, { href: 'https://www.bbc.co.uk/news' });
  assert.equal(meta.siteName, 'Bbc');
  assert.equal(meta.title, 'Bbc');
  assert.equal(meta.description, 'From twitter card');
  assert.equal(meta.favicon, '');
});

test('collect: ignores non-web favicons and long descriptions are clipped', () => {
  const doc = fakeDoc('T', {
    'meta[name="description"]': { content: 'word '.repeat(300) },
    'link[rel~="icon"]': { href: 'data:image/png;base64,AAAA' },
  });
  const meta = M.collect(doc, { href: 'https://example.com' });
  assert.ok(meta.description.length <= M.MAX_DESCRIPTION);
  assert.ok(meta.description.endsWith('…'));
  assert.equal(meta.favicon, '');
});

test('collect: chrome:// pages still produce a usable title', () => {
  const meta = M.collect(fakeDoc(''), { href: 'chrome://settings' });
  assert.equal(meta.title, 'chrome://settings');
  assert.equal(meta.siteName, '');
});

test('cleanTitle strips unread counters and bullets', () => {
  assert.equal(M.cleanTitle('(12+) Inbox'), 'Inbox');
  assert.equal(M.cleanTitle('• Chat'), 'Chat');
  assert.equal(M.cleanTitle(null), '');
});

test('clip keeps short text and cuts long text at a word boundary', () => {
  assert.equal(M.clip('short', 10), 'short');
  assert.equal(M.clip('alpha beta gamma delta', 15), 'alpha beta…');
  assert.equal(M.clip('abcdefghijklmnop', 6), 'abcde…');
});

test('isWebUrl / hostOf', () => {
  assert.equal(M.isWebUrl('https://a.com'), true);
  assert.equal(M.isWebUrl('javascript:alert(1)'), false);
  assert.equal(M.isWebUrl('not a url'), false);
  assert.equal(M.hostOf('https://WWW.Example.com/x'), 'example.com');
  assert.equal(M.hostOf('file:///c:/x'), '');
});

test('siteNameFromHost handles subdomains, ccTLDs and empty input', () => {
  assert.equal(M.siteNameFromHost('docs.github.com'), 'Github');
  assert.equal(M.siteNameFromHost('shop.example.com.au'), 'Example');
  assert.equal(M.siteNameFromHost('localhost'), 'Localhost');
  assert.equal(M.siteNameFromHost(''), '');
});

test('nameSuggestions returns distinct candidates excluding the current name', () => {
  const meta = { title: 'Pull requests', ogTitle: 'acme/repo', siteName: 'GitHub' };
  assert.deepEqual(M.nameSuggestions(meta, 'pull requests'), ['acme/repo', 'GitHub']);
  assert.deepEqual(M.nameSuggestions({ title: 'A', ogTitle: 'a', siteName: '' }, 'x'), ['A']);
  assert.deepEqual(M.nameSuggestions(null, ''), []);
});

test('highlightSegments marks every token occurrence, case-insensitively', () => {
  assert.deepEqual(M.highlightSegments('GitHub Pulls', 'git pull'), [
    { text: 'Git', hit: true },
    { text: 'Hub ', hit: false },
    { text: 'Pull', hit: true },
    { text: 's', hit: false },
  ]);
  assert.deepEqual(M.highlightSegments('abc', ''), [{ text: 'abc', hit: false }]);
  assert.deepEqual(M.highlightSegments('', 'x'), []);
  assert.deepEqual(M.highlightSegments('aaa', 'a'), [{ text: 'aaa', hit: true }]);
});

test('dispositionFor maps gestures to tab targets', () => {
  assert.equal(M.dispositionFor(undefined), 'new');
  assert.equal(M.dispositionFor({ type: 'click', button: 0 }), 'new');
  assert.equal(M.dispositionFor({ type: 'click', button: 0, ctrlKey: true }), 'background');
  assert.equal(M.dispositionFor({ type: 'auxclick', button: 1 }), 'background');
  assert.equal(M.dispositionFor({ type: 'keydown', key: 'Enter' }), 'new');
  assert.equal(M.dispositionFor({ type: 'keydown', key: 'Enter', ctrlKey: true }), 'current');
  assert.equal(M.dispositionFor({ type: 'keydown', key: 'Enter', shiftKey: true }), 'background');
});
