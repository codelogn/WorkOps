'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const M = require('../extension/lib/page-meta.js');
const P = require('../extension/lib/prefs.js');

// Run the real panel functions with a tiny DOM and extension-message boundary.
// No browser packages or permissions are needed for the node:test suite.
function panel(reply) {
  const ids = new Map();
  function element() {
    return {
      children: [], attrs: {}, events: {}, dataset: {},
      style: { setProperty() {}, removeProperty() {} },
      classList: { add() {}, remove() {} },
      _text: '',
      set textContent(value) { this._text = value; this.children = []; },
      get textContent() { return this._text; },
      append(...items) { items.forEach((item) => this.appendChild(item)); },
      appendChild(child) { this.children.push(child); if (child.id) ids.set(child.id, child); },
      setAttribute(key, value) { this.attrs[key] = value; },
      addEventListener(key, fn) { this.events[key] = fn; },
      scrollIntoView() {},
    };
  }
  const get = (id) => {
    if (!ids.has(id)) ids.set(id, element());
    return ids.get(id);
  };
  const messages = [];
  const context = {
    WorkOpsMeta: M, WorkOpsPrefs: P, WorkOpsExport: {},
    URLSearchParams, setTimeout, clearTimeout,
    location: { search: '?view=search&tabId=7&windowId=9', hash: '' },
    document: {
      getElementById: get, createElement: element, createTextNode: (text) => ({ text }),
      querySelectorAll: () => [], addEventListener() {},
      body: element(), documentElement: element(),
    },
    window: { parent: { postMessage() {} }, addEventListener() {} },
    chrome: {
      storage: { onChanged: { addListener() {} } },
      runtime: {
        getURL: (url) => url,
        sendMessage: async (msg) => {
          messages.push(msg);
          return msg.cmd === 'api' ? reply(msg.path) : { ok: true };
        },
      },
    },
  };
  vm.createContext(context);
  const source = fs.readFileSync(path.join(__dirname, '../extension/panel.js'), 'utf8');
  assert.ok(source.includes('  init();'));
  vm.runInContext(source.replace('  init();',
    '  globalThis.panelTest = { state, runSearch, wireEvents };'), context);
  return { ...context.panelTest, get, messages };
}

const link = (id, name) => ({ id, name, url: `https://example.com/${id}`, folderPath: 'Work' });
const ok = (results) => ({ ok: true, data: { results } });

test('empty Search renders compact Recently added after Frequently used, with continuous keyboard navigation', async () => {
  const p = panel((url) => ok(url.includes('/recent') ? [link(2, 'New link')] : [link(1, 'Popular link')]));
  await p.runSearch(' ');
  assert.equal(p.get('results-caption').textContent, 'Frequently used');
  assert.equal(p.get('results').children[1].textContent, 'Recently added');
  assert.equal(p.get('r-1').className, 'result result-recent');
  assert.equal(p.get('r-1').attrs['aria-label'], 'Recently added: New link');
  p.wireEvents();
  p.get('q').events.keydown({ key: 'ArrowDown', preventDefault() {} });
  assert.equal(p.get('q').attrs['aria-activedescendant'], 'r-1');
  assert.equal(p.get('r-1').attrs['aria-selected'], 'true');
  p.get('q').events.keydown({ key: 'Enter', shiftKey: true, preventDefault() {} });
  await new Promise(setImmediate);
  const open = p.messages.find((m) => m.cmd === 'open');
  assert.equal(open.url, 'https://example.com/2');
  assert.equal(open.disposition, 'background');
  assert.equal(open.tabId, '7');
  assert.ok(p.messages.some((m) => m.path === '/api/v1/links/2/opened'));
  p.get('q').events.keydown({ key: 'ArrowUp', preventDefault() {} });
  assert.equal(p.get('q').attrs['aria-activedescendant'], 'r-0');
});

test('recent results retain click and middle-click opening behavior', async () => {
  const p = panel((url) => ok(url.includes('/recent') ? [link(2, 'New')] : []));
  await p.runSearch('');
  assert.equal(p.get('results-caption').textContent, '');
  await p.get('r-0').events.click({});
  await p.get('r-0').events.auxclick({ button: 1 });
  const opened = p.messages.filter((m) => m.cmd === 'open');
  assert.equal(opened[0].disposition, 'new');
  assert.equal(opened[1].disposition, 'background');
});

test('typing a query searches normally and never requests recent links', async () => {
  const p = panel(() => ok([link(3, 'Docs')]));
  await p.runSearch(' docs ');
  assert.equal(p.messages.length, 1);
  assert.ok(p.messages[0].path.endsWith('limit=25&q=docs'));
  assert.equal(p.get('results-caption').textContent, '');
  assert.equal(p.get('r-0').className, 'result');
});

test('older bridges without recent endpoint keep Frequently used working', async () => {
  const p = panel((url) => url.includes('/recent') ? { ok: false, code: 'not-found' } : ok([link(1, 'Popular')]));
  await p.runSearch('');
  assert.equal(p.state.results.length, 1);
  assert.equal(p.state.recentStart, -1);
  assert.equal(p.get('results-empty').hidden, true);
});

test('no links shows the existing empty state and no orphan section header', async () => {
  const p = panel(() => ok([]));
  await p.runSearch('');
  assert.equal(p.get('results-caption').textContent, '');
  assert.equal(p.get('results').children.length, 0);
  assert.equal(p.get('results-empty').hidden, false);
});

test('an earlier empty-query request cannot replace a newer typed search', async () => {
  let finish;
  const p = panel((url) => url.includes('/recent')
    ? new Promise((resolve) => { finish = resolve; })
    : ok([link(url.includes('q=docs') ? 3 : 1, 'Docs')]));
  const earlier = p.runSearch('');
  await p.runSearch('docs');
  finish(ok([link(2, 'Recent')]));
  await earlier;
  assert.equal(p.state.results.length, 1);
  assert.equal(p.state.results[0].id, 3);
  assert.equal(p.state.recentStart, -1);
});

