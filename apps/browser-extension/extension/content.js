/*
 * WorkOps overlay host — injected on demand (activeTab) by background.js.
 * Draws a frosted, semi-transparent frame over the page. The UI itself lives in panel.html
 * (an extension page inside an iframe), so the page can't read or restyle it and the pairing
 * key never enters the page. Communication with the frame is limited to: ready / close / height.
 * Blur and page-dim strength come from the extension's appearance options (lib/prefs.js).
 */
(() => {
  'use strict';
  if (globalThis.__workopsOverlay) return;

  const PANEL_URL = chrome.runtime.getURL('panel.html');
  const EXT_ORIGIN = new URL(PANEL_URL).origin;
  const READY_TIMEOUT_MS = 3000;

  /** @type {null | {host:HTMLElement, frame:HTMLIFrameElement, view:string, readyTimer:number, restoreFocus:Element|null, meta:object}} */
  let state = null;

  const STYLE = `
    :host { all: initial; }
    .backdrop {
      position: fixed; inset: 0; z-index: 2147483646;
      background: rgba(8, 10, 14, var(--wo-dim, 0.18));
      animation: fade .16s ease-out;
    }
    iframe {
      position: fixed; z-index: 2147483647;
      top: max(56px, 11vh); left: 50%;
      width: min(560px, calc(100vw - 24px)); height: 430px;
      max-height: calc(100vh - max(56px, 11vh) - 24px);
      transform: translateX(-50%);
      border: 0; border-radius: 18px; padding: 0; margin: 0;
      background: transparent; color-scheme: normal;
      -webkit-backdrop-filter: blur(var(--wo-blur, 22px)) saturate(170%);
      backdrop-filter: blur(var(--wo-blur, 22px)) saturate(170%);
      box-shadow: 0 24px 70px rgba(0,0,0,.38), 0 0 0 1px rgba(255,255,255,.10);
      animation: pop .18s cubic-bezier(.2,.9,.3,1.2);
      transition: height .14s ease;
    }
    @keyframes fade { from { opacity: 0 } to { opacity: 1 } }
    @keyframes pop { from { opacity: 0; transform: translateX(-50%) translateY(-8px) scale(.98) } to { opacity: 1; transform: translateX(-50%) } }
    @media (prefers-reduced-motion: reduce) { .backdrop, iframe { animation: none; transition: none; } }
  `;

  /** Applies blur / dim from storage; falls back to the CSS defaults if storage is unavailable. */
  function applyPrefs(host) {
    const P = globalThis.WorkOpsPrefs;
    if (!P || !chrome.storage) return;
    chrome.storage.local
      .get(['blur', 'dim'])
      .then((raw) => {
        const prefs = P.normalize(raw);
        host.style.setProperty('--wo-blur', `${prefs.blur}px`);
        host.style.setProperty('--wo-dim', String(prefs.dim / 100));
      })
      .catch(() => {});
  }

  function open(view) {
    const meta = globalThis.WorkOpsMeta.collect(document, location);
    const restoreFocus = document.activeElement;

    const host = document.createElement('workops-overlay');
    host.style.cssText = 'all: initial !important; position: fixed !important; inset: 0 !important; z-index: 2147483647 !important; color-scheme: normal !important;';
    applyPrefs(host);
    const shadow = host.attachShadow({ mode: 'closed' });

    const style = document.createElement('style');
    style.textContent = STYLE;

    const backdrop = document.createElement('div');
    backdrop.className = 'backdrop';
    backdrop.addEventListener('mousedown', (e) => {
      e.preventDefault();
      close();
    });

    const frame = document.createElement('iframe');
    frame.setAttribute('allowtransparency', 'true');
    frame.setAttribute('title', 'WorkOps');
    const params = new URLSearchParams({ mode: 'overlay', view });
    frame.src = `${PANEL_URL}?${params}#${encodeURIComponent(JSON.stringify(meta))}`;

    shadow.append(style, backdrop, frame);
    (document.body || document.documentElement).appendChild(host);

    const readyTimer = setTimeout(() => fallBackToWindow(), READY_TIMEOUT_MS);
    state = { host, frame, view, readyTimer, restoreFocus, meta };
    document.addEventListener('keydown', onPageKeydown, true);
  }

  function close() {
    if (!state) return;
    clearTimeout(state.readyTimer);
    document.removeEventListener('keydown', onPageKeydown, true);
    const { host, restoreFocus } = state;
    state = null;
    host.remove();
    if (restoreFocus && typeof restoreFocus.focus === 'function') {
      try {
        restoreFocus.focus({ preventScroll: true });
      } catch (_) {
        /* element gone */
      }
    }
  }

  /** The page's CSP or a frame-busting script blocked the panel: use a popup window instead. */
  function fallBackToWindow() {
    if (!state) return;
    const { view, meta } = state;
    close();
    chrome.runtime.sendMessage({ cmd: 'overlay-failed', view, meta }).catch(() => {});
  }

  function onPageKeydown(e) {
    // Focus can land back on the page (e.g. user clicked the scrollbar); Esc still closes.
    if (e.key === 'Escape' && state) {
      e.stopPropagation();
      close();
    }
  }

  window.addEventListener('message', (e) => {
    if (!state || e.source !== state.frame.contentWindow || e.origin !== EXT_ORIGIN) return;
    const msg = e.data;
    if (!msg || typeof msg !== 'object') return;
    switch (msg.type) {
      case 'workops:ready':
        clearTimeout(state.readyTimer);
        state.frame.focus();
        break;
      case 'workops:height': {
        const h = Number(msg.height);
        if (Number.isFinite(h) && h > 0) state.frame.style.height = `${Math.ceil(h)}px`;
        break;
      }
      case 'workops:close':
        close();
        break;
    }
  });

  globalThis.__workopsOverlay = {
    toggle(view) {
      const v = view === 'search' ? 'search' : 'add';
      if (!state) return open(v);
      if (state.view === v) return close();
      state.view = v;
      state.frame.contentWindow.postMessage({ type: 'workops:view', view: v }, EXT_ORIGIN);
      state.frame.focus();
    },
  };
})();
