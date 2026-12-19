/*
 * WorkOps — page metadata + small pure helpers.
 * Loaded as a classic script in the page (content script world) and in panel.html,
 * and via require() by the Node tests. Exposes globalThis.WorkOpsMeta in the browser.
 */
(function (root) {
  'use strict';

  const MAX_DESCRIPTION = 500;

  /** Collapses whitespace runs and trims. */
  function squash(value) {
    return String(value == null ? '' : value).replace(/\s+/g, ' ').trim();
  }

  /** Clips to max chars at a word boundary when possible, adding an ellipsis. */
  function clip(value, max) {
    const s = squash(value);
    if (s.length <= max) return s;
    const cut = s.slice(0, max - 1);
    const space = cut.lastIndexOf(' ');
    return (space > max * 0.6 ? cut.slice(0, space) : cut).replace(/[\s.,;:!-]+$/, '') + '…';
  }

  /** "(3) Inbox — Mail" → "Inbox — Mail": drops unread counters some sites prefix. */
  function cleanTitle(title) {
    return squash(title).replace(/^\(\d+\+?\)\s*/, '').replace(/^[•●]\s*/, '');
  }

  function isWebUrl(url) {
    try {
      const u = new URL(String(url));
      return u.protocol === 'http:' || u.protocol === 'https:';
    } catch (_) {
      return false;
    }
  }

  /** "https://www.github.com/x" → "github.com"; "" for non-web URLs. */
  function hostOf(url) {
    if (!isWebUrl(url)) return '';
    return new URL(String(url)).hostname.toLowerCase().replace(/^www\./, '');
  }

  /** "docs.github.com" → "Github"; used when a site declares no og:site_name. */
  function siteNameFromHost(host) {
    const parts = String(host || '').split('.').filter(Boolean);
    if (parts.length === 0) return '';
    // Skip common second-level suffixes (co.uk, com.au …) to find the brand label.
    let i = parts.length >= 2 ? parts.length - 2 : 0;
    if (parts.length >= 3 && /^(co|com|org|net|gov|ac|edu)$/.test(parts[i]) && parts[i + 1].length === 2) i -= 1;
    const label = parts[i] || parts[0];
    return label.charAt(0).toUpperCase() + label.slice(1);
  }

  function metaContent(doc, selectors) {
    for (const selector of selectors) {
      const el = doc.querySelector(selector);
      const value = el && squash(el.getAttribute('content'));
      if (value) return value;
    }
    return '';
  }

  /**
   * Reads what the bookmark form is pre-filled with.
   * @param {Document} doc
   * @param {{href:string}} loc
   */
  function collect(doc, loc) {
    const url = String(loc.href || '');
    const host = hostOf(url);
    const ogTitle = metaContent(doc, ['meta[property="og:title"]', 'meta[name="twitter:title"]']);
    const siteName =
      metaContent(doc, ['meta[property="og:site_name"]', 'meta[name="application-name"]', 'meta[name="apple-mobile-web-app-title"]']) ||
      siteNameFromHost(host);
    const pageTitle = cleanTitle(doc.title) || cleanTitle(ogTitle) || siteName || host || url;
    const description = clip(
      metaContent(doc, [
        'meta[name="description"]',
        'meta[property="og:description"]',
        'meta[name="twitter:description"]',
        'meta[itemprop="description"]',
      ]),
      MAX_DESCRIPTION
    );

    let favicon = '';
    const iconEl = doc.querySelector('link[rel~="icon"], link[rel="apple-touch-icon"]');
    if (iconEl && iconEl.getAttribute('href')) {
      try {
        favicon = new URL(iconEl.getAttribute('href'), url).href;
      } catch (_) {
        favicon = '';
      }
    }

    return {
      url,
      title: pageTitle,
      ogTitle: cleanTitle(ogTitle),
      siteName: squash(siteName),
      description,
      favicon: isWebUrl(favicon) ? favicon : '',
    };
  }

  /** Distinct, non-empty name suggestions for the chip row (current name excluded). */
  function nameSuggestions(meta, currentName) {
    const seen = new Set([squash(currentName).toLowerCase()]);
    const out = [];
    for (const candidate of [meta && meta.title, meta && meta.ogTitle, meta && meta.siteName]) {
      const value = squash(candidate);
      const key = value.toLowerCase();
      if (value && !seen.has(key)) {
        seen.add(key);
        out.push(value);
      }
    }
    return out;
  }

  /**
   * Splits text into [{text, hit}] segments where hit marks query-token matches,
   * so the UI can highlight without innerHTML.
   */
  function highlightSegments(text, query) {
    const source = String(text == null ? '' : text);
    const tokens = String(query || '')
      .toLowerCase()
      .split(/\s+/)
      .filter(Boolean)
      .sort((a, b) => b.length - a.length);
    if (!source || tokens.length === 0) return source ? [{ text: source, hit: false }] : [];

    const lower = source.toLowerCase();
    const marks = new Array(source.length).fill(false);
    for (const token of tokens) {
      let from = 0;
      let at;
      while ((at = lower.indexOf(token, from)) !== -1) {
        for (let k = at; k < at + token.length; k++) marks[k] = true;
        from = at + token.length;
      }
    }

    const segments = [];
    for (let i = 0; i < source.length; i++) {
      const last = segments[segments.length - 1];
      if (last && last.hit === marks[i]) last.text += source[i];
      else segments.push({ text: source[i], hit: marks[i] });
    }
    return segments;
  }

  /** Which tab an "open result" gesture targets. */
  function dispositionFor(event) {
    if (!event) return 'new';
    if (event.button === 1 || ((event.ctrlKey || event.metaKey) && event.type === 'click')) return 'background';
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) return 'current';
    if (event.key === 'Enter' && event.shiftKey) return 'background';
    return 'new';
  }

  const api = {
    squash,
    clip,
    cleanTitle,
    isWebUrl,
    hostOf,
    siteNameFromHost,
    collect,
    nameSuggestions,
    highlightSegments,
    dispositionFor,
    MAX_DESCRIPTION,
  };

  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.WorkOpsMeta = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
