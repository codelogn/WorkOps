'use strict';
// Run: node --test apps/browser-extension/tests
const test = require('node:test');
const assert = require('node:assert/strict');
const X = require('../extension/lib/export.js');

function fakeDoc() {
  const clicked = [];
  const doc = {
    clicked,
    body: { appendChild() {} },
    createElement() {
      const a = { style: {}, click() { clicked.push({ href: a.href, download: a.download }); }, remove() {} };
      return a;
    },
  };
  return doc;
}

test('safeFileName: keeps a normal name', () => {
  assert.equal(X.safeFileName('workops-bookmarks-2026-12-17.csv'), 'workops-bookmarks-2026-12-17.csv');
});

test('safeFileName: strips path and reserved characters, adds .csv', () => {
  assert.equal(X.safeFileName('../../evil/name'), 'evil-name.csv');
  assert.equal(X.safeFileName('C:\\temp\\x.csv'), 'C-temp-x.csv');
  assert.equal(X.safeFileName('a<b>c?.CSV'), 'a-b-c-.CSV');
});

test('safeFileName: empty or absurd names fall back', () => {
  for (const bad of [undefined, null, '', '   ', '...', 'x'.repeat(200)]) assert.equal(X.safeFileName(bad), 'workops-bookmarks.csv');
});

test('exportBookmarks: downloads the CSV with a UTF-8 BOM', async () => {
  const doc = fakeDoc();
  const calls = [];
  let blobText = null;
  const realCreate = URL.createObjectURL;
  URL.createObjectURL = (blob) => {
    blobText = blob.arrayBuffer();
    return 'blob:test';
  };
  try {
    const result = await X.exportBookmarks(async (method, path) => {
      calls.push(`${method} ${path}`);
      return { ok: true, data: { fileName: 'workops-bookmarks-2026-12-17.csv', count: 2, csv: 'Name,URL\r\nA,https://a.com\r\n' } };
    }, doc);

    assert.deepEqual(calls, ['GET /api/v1/links/export']);
    assert.deepEqual(result, { ok: true, count: 2, fileName: 'workops-bookmarks-2026-12-17.csv' });
    assert.deepEqual(doc.clicked, [{ href: 'blob:test', download: 'workops-bookmarks-2026-12-17.csv' }]);
    const bytes = Buffer.from(await blobText);
    assert.deepEqual([...bytes.subarray(0, 3)], [0xef, 0xbb, 0xbf], 'UTF-8 BOM');
    assert.equal(bytes.subarray(3).toString('utf8'), 'Name,URL\r\nA,https://a.com\r\n');
  } finally {
    URL.createObjectURL = realCreate;
  }
});

test('exportBookmarks: API errors are passed through without downloading', async () => {
  const doc = fakeDoc();
  const result = await X.exportBookmarks(async () => ({ ok: false, code: 'offline', error: 'WorkOps isn’t running.' }), doc);
  assert.deepEqual(result, { ok: false, code: 'offline', error: 'WorkOps isn’t running.' });
  assert.equal(doc.clicked.length, 0);
});

test('exportBookmarks: no response or malformed data is an error', async () => {
  const doc = fakeDoc();
  assert.equal((await X.exportBookmarks(async () => null, doc)).ok, false);
  const bad = await X.exportBookmarks(async () => ({ ok: true, data: { count: 1 } }), doc);
  assert.deepEqual(bad, { ok: false, error: 'WorkOps returned an unexpected response.' });
  assert.equal(doc.clicked.length, 0);
});

test('summary: singular, plural and error text', () => {
  assert.equal(X.summary({ ok: true, count: 1, fileName: 'f.csv' }), 'Exported 1 bookmark to f.csv');
  assert.equal(X.summary({ ok: true, count: 3, fileName: 'f.csv' }), 'Exported 3 bookmarks to f.csv');
  assert.equal(X.summary({ ok: false, error: 'Nope' }), 'Nope');
});
