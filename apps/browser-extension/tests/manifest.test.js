'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const root = path.join(__dirname, '..', 'extension');
const manifest = JSON.parse(fs.readFileSync(path.join(root, 'manifest.json'), 'utf8'));
const exists = (rel) => fs.existsSync(path.join(root, rel));

test('manifest is MV3 with the minimum permissions', () => {
  assert.equal(manifest.manifest_version, 3);
  assert.deepEqual([...manifest.permissions].sort(), ['activeTab', 'favicon', 'scripting', 'storage']);
  assert.deepEqual(manifest.host_permissions, ['http://127.0.0.1/*']);
  assert.equal(manifest.content_scripts, undefined, 'content script must be injected on demand only');
});

test('every file the manifest references exists', () => {
  const refs = [
    manifest.background.service_worker,
    manifest.options_ui.page,
    ...Object.values(manifest.icons),
    ...Object.values(manifest.action.default_icon),
    ...manifest.web_accessible_resources.flatMap((r) => r.resources),
  ];
  for (const ref of refs) assert.ok(exists(ref), `missing ${ref}`);
});

test('every local script/stylesheet/image referenced from HTML exists', () => {
  for (const page of ['panel.html', 'options.html']) {
    const html = fs.readFileSync(path.join(root, page), 'utf8');
    for (const [, ref] of html.matchAll(/(?:src|href)="([^"#:]+)"/g)) {
      assert.ok(exists(ref), `${page} references missing ${ref}`);
    }
  }
});

test('files injected by background.js exist', () => {
  const bg = fs.readFileSync(path.join(root, 'background.js'), 'utf8');
  const files = bg.match(/files:\s*\[([^\]]+)\]/)[1].match(/'([^']+)'/g).map((s) => s.slice(1, -1));
  for (const f of files) assert.ok(exists(f), `missing injected file ${f}`);
});

test('panel.html declares no color-scheme (keeps the overlay iframe transparent)', () => {
  const html = fs.readFileSync(path.join(root, 'panel.html'), 'utf8');
  assert.ok(!/<meta[^>]+color-scheme/i.test(html));
  const css = fs.readFileSync(path.join(root, 'panel.css'), 'utf8');
  assert.ok(!/(^|[\s;{])color-scheme\s*:/im.test(css));
});

test('prefs.js is injected before content.js (overlay reads blur/dim from it)', () => {
  const bg = fs.readFileSync(path.join(root, 'background.js'), 'utf8');
  const files = bg.match(/files:\s*\[([^\]]+)\]/)[1].match(/'([^']+)'/g).map((s) => s.slice(1, -1));
  assert.ok(files.indexOf('lib/prefs.js') >= 0 && files.indexOf('lib/prefs.js') < files.indexOf('content.js'));
});

test('panel and options load prefs.js and export.js before their own script', () => {
  for (const [page, own] of [['panel.html', 'panel.js'], ['options.html', 'options.js']]) {
    const html = fs.readFileSync(path.join(root, page), 'utf8');
    const order = [...html.matchAll(/<script src="([^"]+)"/g)].map((m) => m[1]);
    for (const lib of ['lib/prefs.js', 'lib/export.js']) {
      assert.ok(order.indexOf(lib) >= 0 && order.indexOf(lib) < order.indexOf(own), `${page}: ${lib} must load before ${own}`);
    }
  }
});
