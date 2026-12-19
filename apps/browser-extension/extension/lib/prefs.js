/*
 * Appearance preferences shared by the panel, the overlay host (content.js) and the options page.
 * Pure functions: clamp stored values and resolve the active theme (including "Match WorkOps").
 * Exposed as globalThis.WorkOpsPrefs in the browser and module.exports in Node (tests).
 */
(function (root, factory) {
  const api = factory();
  if (typeof module === 'object' && module.exports) module.exports = api;
  else root.WorkOpsPrefs = api;
})(typeof globalThis !== 'undefined' ? globalThis : this, function () {
  'use strict';

  const THEMES = ['workops', 'auto', 'dark', 'light'];
  const DEFAULTS = Object.freeze({ theme: 'workops', matchOpacity: true, opacity: 72, blur: 22, dim: 18 });
  /** [min, max] for each numeric preference: panel tint %, page blur px, page dim %. */
  const LIMITS = Object.freeze({ opacity: [10, 100], blur: [0, 40], dim: [0, 60] });
  const KEYS = ['matchOpacity', 'theme', 'opacity', 'blur', 'dim', 'workopsAppearance'];

  function clampNumber(value, [min, max], fallback) {
    const n = Number(value);
    if (value === null || value === undefined || value === '' || !Number.isFinite(n)) return fallback;
    return Math.min(max, Math.max(min, Math.round(n)));
  }

  /** Stored values (possibly missing or junk) → a complete, valid preferences object. */
  function normalize(raw) {
    const s = raw || {};
    return {
      theme: THEMES.includes(s.theme) ? s.theme : DEFAULTS.theme,
      matchOpacity: s.matchOpacity !== false,
      opacity: clampNumber(s.opacity, LIMITS.opacity, DEFAULTS.opacity),
      blur: clampNumber(s.blur, LIMITS.blur, DEFAULTS.blur),
      dim: clampNumber(s.dim, LIMITS.dim, DEFAULTS.dim),
    };
  }

  /** "#2B2D30" → "43, 45, 48" (for rgba(var(--tint), a)); null when not a 6-digit hex colour. */
  function hexToTint(hex) {
    const m = /^#?([0-9a-f]{6})$/i.exec(String(hex || '').trim());
    if (!m) return null;
    const n = parseInt(m[1], 16);
    return `${(n >> 16) & 255}, ${(n >> 8) & 255}, ${n & 255}`;
  }

  /**
   * Which palette and tint to draw with.
   * - dark / light / auto: that palette, built-in tint.
   * - workops: the palette and background WorkOps reported (cached), or "auto" until it has been fetched.
   * @returns {{palette: 'dark'|'light'|'auto', tint: string|null}}
   */
  function resolveTheme(theme, appearance) {
    if (theme !== 'workops') {
      return { palette: ['dark', 'light'].includes(theme) ? theme : 'auto', tint: null };
    }
    const a = appearance && typeof appearance === 'object' ? appearance : null;
    const palette = a && ['dark', 'light', 'auto'].includes(a.palette) ? a.palette : 'auto';
    return { palette, tint: a ? hexToTint(a.background) : null };
  }

  /** Only Match WorkOps follows app opacity. Older bridges keep the local slider fallback. */
  function resolveOpacity(prefs, appearance) {
    return prefs.theme === 'workops' && prefs.matchOpacity
      ? clampNumber(appearance && appearance.opacity, LIMITS.opacity, prefs.opacity)
      : prefs.opacity;
  }

  return { resolveOpacity, THEMES, DEFAULTS, LIMITS, KEYS, normalize, hexToTint, resolveTheme, clampNumber };
});
