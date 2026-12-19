/*
 * WorkOps extension service worker.
 * - Opens the glass overlay in the current tab (or a popup window where pages can't be scripted).
 * - Is the only place that talks to the WorkOps Browser Bridge, so the pairing key never
 *   enters a web page's process.
 */
'use strict';

const DEFAULT_PORT = 5838;
const REQUEST_TIMEOUT_MS = 6000;
const EXT_ORIGIN = chrome.runtime.getURL('');

// ------------------------------------------------------------------ entry points

chrome.action.onClicked.addListener((tab) => openPanel(tab, 'add'));

chrome.commands.onCommand.addListener((command, tab) => {
  if (command === 'open-search') openPanel(tab, 'search');
});

chrome.runtime.onInstalled.addListener((details) => {
  if (details.reason === 'install') chrome.runtime.openOptionsPage();
});

async function openPanel(tab, view) {
  if (!tab || tab.id == null) {
    const [active] = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
    tab = active;
  }
  if (!tab) return;

  try {
    await chrome.scripting.executeScript({
      target: { tabId: tab.id },
      files: ['lib/page-meta.js', 'lib/prefs.js', 'content.js'],
    });
    await chrome.scripting.executeScript({
      target: { tabId: tab.id },
      func: (v) => globalThis.__workopsOverlay && globalThis.__workopsOverlay.toggle(v),
      args: [view],
    });
  } catch (_) {
    // chrome://, the Web Store, PDF viewer, etc. cannot be scripted.
    await openWindow(tab, view, { url: tab.url || '', title: tab.title || '' });
  }
}

/** Fallback: the same panel in a small popup window centred over the browser window. */
async function openWindow(tab, view, meta) {
  const width = 540;
  const height = 620;
  const params = new URLSearchParams({
    mode: 'window',
    view,
    tabId: String(tab && tab.id != null ? tab.id : ''),
    windowId: String(tab && tab.windowId != null ? tab.windowId : ''),
  });
  const url = `${chrome.runtime.getURL('panel.html')}?${params}#${encodeURIComponent(JSON.stringify(meta || {}))}`;

  const opts = { url, type: 'popup', width, height, focused: true };
  try {
    if (tab && tab.windowId != null) {
      const w = await chrome.windows.get(tab.windowId);
      if (w.left != null && w.width != null) {
        opts.left = Math.max(0, Math.round(w.left + (w.width - width) / 2));
        opts.top = Math.max(0, Math.round((w.top || 0) + 80));
      }
    }
  } catch (_) {
    /* position is cosmetic */
  }
  await chrome.windows.create(opts);
}

// ------------------------------------------------------------------ messaging

chrome.runtime.onMessage.addListener((msg, sender, sendResponse) => {
  if (!msg || sender.id !== chrome.runtime.id) return false;
  const fromExtensionPage = typeof sender.url === 'string' && sender.url.startsWith(EXT_ORIGIN);

  switch (msg.cmd) {
    case 'api':
      if (!fromExtensionPage) return false;
      callApi(msg).then(sendResponse);
      return true;

    case 'open':
      if (!fromExtensionPage) return false;
      openUrl(msg, sender).then(sendResponse, (e) => sendResponse({ ok: false, error: String(e) }));
      return true;

    case 'overlay-failed':
      // Sent by content.js when the page blocked the overlay frame.
      openWindow(sender.tab, msg.view === 'search' ? 'search' : 'add', sanitizeMeta(msg.meta));
      return false;

    case 'open-options':
      chrome.runtime.openOptionsPage();
      return false;

    case 'open-shortcuts':
      if (!fromExtensionPage) return false;
      chrome.tabs.create({ url: 'chrome://extensions/shortcuts' });
      return false;

    default:
      return false;
  }
});

function sanitizeMeta(meta) {
  const m = meta && typeof meta === 'object' ? meta : {};
  const pick = (v, n) => (typeof v === 'string' ? v.slice(0, n) : '');
  return {
    url: pick(m.url, 4000),
    title: pick(m.title, 500),
    ogTitle: pick(m.ogTitle, 500),
    siteName: pick(m.siteName, 200),
    description: pick(m.description, 1000),
    favicon: pick(m.favicon, 2000),
  };
}

// ------------------------------------------------------------------ Browser Bridge API

async function getConfig() {
  const c = await chrome.storage.local.get(['port', 'apiKey']);
  const port = Number(c.port);
  return {
    port: Number.isInteger(port) && port >= 1024 && port <= 65535 ? port : DEFAULT_PORT,
    apiKey: typeof c.apiKey === 'string' ? c.apiKey.trim() : '',
  };
}

/**
 * msg: { method, path, body?, override?: {port, apiKey} }
 * resolves: { ok, status, data?, code?: 'not-paired'|'offline'|'bad-key'|'error', error? }
 */
async function callApi(msg) {
  const path = String(msg.path || '');
  if (!path.startsWith('/api/v1/')) return { ok: false, status: 0, code: 'error', error: 'Invalid API path.' };

  const cfg = msg.override
    ? { port: Number(msg.override.port) || DEFAULT_PORT, apiKey: String(msg.override.apiKey || '').trim() }
    : await getConfig();
  if (!cfg.apiKey) {
    return { ok: false, status: 0, code: 'not-paired', error: 'Paste your WorkOps pairing key in the extension options.' };
  }

  const method = ['GET', 'POST', 'PUT'].includes(msg.method) ? msg.method : 'GET';
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), REQUEST_TIMEOUT_MS);
  try {
    const res = await fetch(`http://127.0.0.1:${cfg.port}${path}`, {
      method,
      headers: {
        Authorization: `Bearer ${cfg.apiKey}`,
        ...(msg.body !== undefined ? { 'Content-Type': 'application/json' } : {}),
      },
      body: msg.body !== undefined ? JSON.stringify(msg.body) : undefined,
      signal: controller.signal,
      cache: 'no-store',
    });
    let data = null;
    try {
      data = await res.json();
    } catch (_) {
      data = null;
    }
    if (res.ok) return { ok: true, status: res.status, data };
    const badKey = res.status === 401 || res.status === 403;
    return {
      ok: false,
      status: res.status,
      code: badKey ? 'bad-key' : 'error',
      error: badKey
        ? 'WorkOps rejected the pairing key. Copy it again from WorkOps → Settings → Browser Extension.'
        : (data && data.error) || `WorkOps returned ${res.status}.`,
    };
  } catch (_) {
    return {
      ok: false,
      status: 0,
      code: 'offline',
      error: `Can't reach WorkOps on port ${cfg.port}. Is WorkOps running?`,
    };
  } finally {
    clearTimeout(timer);
  }
}

// ------------------------------------------------------------------ opening links

/** msg: { url, disposition: 'new'|'current'|'background', tabId?, windowId? } */
async function openUrl(msg, sender) {
  let target;
  try {
    target = new URL(String(msg.url));
  } catch (_) {
    return { ok: false, error: 'Invalid URL.' };
  }
  if (target.protocol !== 'http:' && target.protocol !== 'https:') return { ok: false, error: 'Only web links can be opened.' };

  const senderTab = sender.tab; // set when the panel is the in-page overlay
  const tabId = senderTab ? senderTab.id : toInt(msg.tabId);
  const windowId = senderTab ? senderTab.windowId : toInt(msg.windowId);

  if (msg.disposition === 'current' && tabId != null) {
    await chrome.tabs.update(tabId, { url: target.href, active: true });
    return { ok: true };
  }

  const props = { url: target.href, active: msg.disposition !== 'background' };
  if (windowId != null) props.windowId = windowId;
  if (tabId != null) props.openerTabId = tabId;
  try {
    await chrome.tabs.create(props);
  } catch (_) {
    // The origin window may have closed; open wherever Chrome chooses.
    await chrome.tabs.create({ url: target.href, active: props.active });
  }
  if (props.active && windowId != null) chrome.windows.update(windowId, { focused: true }).catch(() => {});
  return { ok: true };
}

function toInt(v) {
  const n = Number(v);
  return v !== '' && v != null && Number.isInteger(n) ? n : null;
}
