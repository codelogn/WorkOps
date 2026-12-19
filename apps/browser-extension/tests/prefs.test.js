'use strict';
// Run: node --test apps/browser-extension/tests
const test = require('node:test');
const assert = require('node:assert/strict');
const P = require('../extension/lib/prefs.js');

test('normalize: missing values fall back to defaults (Match WorkOps theme)', () => {
  assert.deepEqual(P.normalize(undefined), { theme: 'workops', matchOpacity: true, opacity: 72, blur: 22, dim: 18 });
  assert.deepEqual(P.normalize({}), P.DEFAULTS);
});

test('normalize: keeps valid values and rounds', () => {
  assert.deepEqual(P.normalize({ theme: 'light', opacity: 40.6, blur: '8', dim: 0 }), { theme: 'light', matchOpacity: true, opacity: 41, blur: 8, dim: 0 });
});

test('normalize: clamps out-of-range values to the limits', () => {
  assert.deepEqual(P.normalize({ opacity: 3, blur: 99, dim: -5 }), { theme: 'workops', matchOpacity: true, opacity: 10, blur: 40, dim: 0 });
  assert.deepEqual(P.normalize({ opacity: 140 }).opacity, 100);
});

test('normalize: junk becomes the default, unknown theme becomes workops', () => {
  assert.deepEqual(P.normalize({ theme: 'neon', opacity: 'abc', blur: null, dim: '' }), P.DEFAULTS);
  assert.equal(P.normalize({ opacity: NaN }).opacity, 72);
});

test('normalize: legacy themes from older versions still work', () => {
  for (const t of ['auto', 'dark', 'light']) assert.equal(P.normalize({ theme: t }).theme, t);
});

test('hexToTint: converts #RRGGBB and rejects other forms', () => {
  assert.equal(P.hexToTint('#2B2D30'), '43, 45, 48');
  assert.equal(P.hexToTint('ffffff'), '255, 255, 255');
  assert.equal(P.hexToTint(' #0a84ff '), '10, 132, 255');
  for (const bad of [null, undefined, '', '#abc', '#FF2B2D30', 'red', '#GGGGGG']) assert.equal(P.hexToTint(bad), null);
});

test('resolveTheme: fixed themes use the built-in tint', () => {
  assert.deepEqual(P.resolveTheme('dark', { palette: 'light', background: '#FFFFFF' }), { palette: 'dark', tint: null });
  assert.deepEqual(P.resolveTheme('light'), { palette: 'light', tint: null });
  assert.deepEqual(P.resolveTheme('auto'), { palette: 'auto', tint: null });
  assert.deepEqual(P.resolveTheme('bogus'), { palette: 'auto', tint: null });
});

test('resolveTheme: workops uses the cached WorkOps colours', () => {
  assert.deepEqual(P.resolveTheme('workops', { theme: 'dark', background: '#2B2D30', palette: 'dark' }), { palette: 'dark', tint: '43, 45, 48' });
  assert.deepEqual(P.resolveTheme('workops', { theme: 'light', background: '#F5F5F7', palette: 'light' }), { palette: 'light', tint: '245, 245, 247' });
});

test('resolveTheme: workops without a usable colour follows the reported palette', () => {
  assert.deepEqual(P.resolveTheme('workops', { theme: 'light', background: null, palette: 'light' }), { palette: 'light', tint: null });
  assert.deepEqual(P.resolveTheme('workops', { palette: 'weird', background: 'nope' }), { palette: 'auto', tint: null });
});

test('resolveTheme: workops before the first fetch falls back to system palette', () => {
  assert.deepEqual(P.resolveTheme('workops', undefined), { palette: 'auto', tint: null });
  assert.deepEqual(P.resolveTheme('workops', 'garbage'), { palette: 'auto', tint: null });
});

test('matchOpacity: enabled by default, only explicit false opts out', () => {
  assert.equal(P.normalize({ matchOpacity: false }).matchOpacity, false);
  for (const value of [undefined, null, true, 'false', 0]) {
    assert.equal(P.normalize({ matchOpacity: value }).matchOpacity, true);
  }
});

test('resolveOpacity: follows WorkOps only when theme and checkbox match', () => {
  const app = { opacity: 63 };
  assert.equal(P.resolveOpacity(P.normalize({}), app), 63);
  assert.equal(P.resolveOpacity(P.normalize({ opacity: 42, matchOpacity: false }), app), 42);
  for (const theme of ['auto', 'dark', 'light']) {
    assert.equal(P.resolveOpacity(P.normalize({ theme, opacity: 42 }), app), 42);
  }
});

test('resolveOpacity: clamps app values, falls back for older bridges and invalid data', () => {
  const prefs = P.normalize({ opacity: 42 });
  assert.equal(P.resolveOpacity(prefs, { opacity: 2 }), 10);
  assert.equal(P.resolveOpacity(prefs, { opacity: 120 }), 100);
  assert.equal(P.resolveOpacity(prefs, { opacity: 60.8 }), 61);
  for (const app of [undefined, null, {}, { opacity: null }, { opacity: '' }, { opacity: 'junk' }]) {
    assert.equal(P.resolveOpacity(prefs, app), 42);
  }
});
