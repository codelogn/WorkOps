'use strict';

const $ = (id) => document.getElementById(id);
const P = globalThis.WorkOpsPrefs;
const X = globalThis.WorkOpsExport;
const DEFAULT_PORT = 5838;
const BUILT_IN_TINT = { dark: '22, 24, 30', light: '249, 250, 253' };
const SLIDERS = { opacity: '%', blur: 'px', dim: '%' };

async function load() {
  const s = await chrome.storage.local.get(['apiKey', 'port']);
  $('apiKey').value = s.apiKey || '';
  $('port').value = s.port || DEFAULT_PORT;
  for (const [key, unit] of Object.entries(SLIDERS)) {
    const [min, max] = P.LIMITS[key];
    Object.assign($(key), { min, max });
    $(key).addEventListener('input', () => {
      $(`${key}Out`).textContent = `${$(key).value}${unit}`;
      const changes = { [key]: Number($(key).value) };
      if (key === 'opacity') {
        changes.matchOpacity = false;
        $('matchOpacity').checked = false;
      }
      chrome.storage.local.set(changes);
    });
  }
  await loadAppearance();
  await renderShortcuts();
  if (s.apiKey) test(false);
}

// ---------------------------------------------------------------- appearance

async function loadAppearance() {
  const prefs = P.normalize(await chrome.storage.local.get(P.KEYS));
  $('theme').value = prefs.theme;
  $('matchOpacity').checked = prefs.matchOpacity;
  for (const [key, unit] of Object.entries(SLIDERS)) {
    $(key).value = prefs[key];
    $(`${key}Out`).textContent = `${prefs[key]}${unit}`;
  }
  await renderPreview();
}

/** Mirrors the panel: same palette / tint resolution, opacity, blur and dim. */
async function renderPreview() {
  const stored = await chrome.storage.local.get(P.KEYS);
  const prefs = P.normalize(stored);
  let { palette, tint } = P.resolveTheme(prefs.theme, stored.workopsAppearance);
  if (palette === 'auto') palette = matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';

  const pv = $('preview');
  pv.dataset.palette = palette;
  pv.style.setProperty('--tint', tint || BUILT_IN_TINT[palette]);
  pv.style.setProperty('--alpha', String(P.resolveOpacity(prefs, stored.workopsAppearance) / 100));
  pv.style.setProperty('--blur', `${prefs.blur}px`);
  pv.style.setProperty('--dim', String(prefs.dim / 100));

  $('matchOpacity').checked = prefs.matchOpacity;
  $('matchOpacity').disabled = prefs.theme !== 'workops';
  const opacity = P.resolveOpacity(prefs, stored.workopsAppearance);
  $('opacityOut').textContent = `${opacity}%`;
  $('opacity').value = opacity;

  const a = stored.workopsAppearance;
  $('workopsInfo').hidden = prefs.theme !== 'workops';
  if (a && a.background) {
    $('workopsSwatch').style.background = a.background;
    $('workopsText').textContent = `Using WorkOps background ${a.background} (${a.palette === 'light' ? 'dark' : 'light'} text).`;
  } else if (a) {
    $('workopsSwatch').style.background = 'transparent';
    $('workopsText').textContent = `WorkOps has no custom background; using its ${a.theme} theme.`;
  } else {
    $('workopsSwatch').style.background = 'transparent';
    $('workopsText').textContent = 'Not fetched yet: connect to WorkOps, then Refresh.';
  }
}

async function refreshWorkOps() {
  $('workopsText').textContent = 'Asking WorkOps…';
  const res = await chrome.runtime.sendMessage({ cmd: 'api', method: 'GET', path: '/api/v1/appearance' });
  if (res && res.ok && res.data) await chrome.storage.local.set({ workopsAppearance: res.data });
  else $('workopsText').textContent = res ? res.error : 'No response from the extension.';
  if (res && res.ok) await renderPreview();
}

async function resetAppearance() {
  await chrome.storage.local.set({ theme: P.DEFAULTS.theme, matchOpacity: P.DEFAULTS.matchOpacity, opacity: P.DEFAULTS.opacity, blur: P.DEFAULTS.blur, dim: P.DEFAULTS.dim });
  await loadAppearance();
  refreshWorkOps();
}

async function exportCsv() {
  const btn = $('exportCsv');
  btn.disabled = true;
  setExportStatus('Exporting…');
  const result = await X.exportBookmarks(
    (method, path) => chrome.runtime.sendMessage({ cmd: 'api', method, path }).catch(() => null),
    document,
  );
  btn.disabled = false;
  setExportStatus(X.summary(result), result.ok ? 'ok' : 'bad');
}

function setExportStatus(text, kind) {
  $('exportStatus').textContent = text;
  $('exportStatus').className = `status ${kind || ''}`;
}

function readPort() {
  const n = Number($('port').value);
  return Number.isInteger(n) && n >= 1024 && n <= 65535 ? n : DEFAULT_PORT;
}

function setStatus(text, kind) {
  const el = $('status');
  el.textContent = text;
  el.className = `status ${kind || ''}`;
}

async function test(save = true) {
  const apiKey = $('apiKey').value.trim();
  const port = readPort();
  $('port').value = port;
  if (save) await chrome.storage.local.set({ apiKey, port });
  if (!apiKey) return setStatus('Paste the pairing key first.', 'bad');

  setStatus('Testing…');
  const res = await chrome.runtime.sendMessage({ cmd: 'api', method: 'GET', path: '/api/v1/ping', override: { port, apiKey } });
  if (res && res.ok) {
    setStatus(`✓ Connected to WorkOps ${res.data.version || ''}`.trim(), 'ok');
    if ($('theme').value === 'workops') refreshWorkOps();
  }
  else setStatus(res ? res.error : 'No response from the extension.', 'bad');
}

async function renderShortcuts() {
  const list = $('shortcuts');
  list.textContent = '';
  const labels = { _execute_action: 'Save the current page', 'open-search': 'Search WorkOps links' };
  for (const c of await chrome.commands.getAll()) {
    const li = document.createElement('li');
    const name = document.createElement('span');
    name.textContent = labels[c.name] || c.description || c.name;
    const key = document.createElement('kbd');
    key.textContent = c.shortcut || 'Not set';
    li.append(name, key);
    list.appendChild(li);
  }
}

$('test').addEventListener('click', () => test(true));
$('apiKey').addEventListener('keydown', (e) => {
  if (e.key === 'Enter') test(true);
});
$('toggleKey').addEventListener('click', () => {
  const shown = $('apiKey').type === 'text';
  $('apiKey').type = shown ? 'password' : 'text';
  $('toggleKey').textContent = shown ? 'Show' : 'Hide';
});
$('theme').addEventListener('change', async () => {
  await chrome.storage.local.set({ theme: $('theme').value });
  if ($('theme').value === 'workops') refreshWorkOps();
});
$('refreshWorkops').addEventListener('click', (e) => {
  e.preventDefault(); // inside a <label>
  refreshWorkOps();
});
$('matchOpacity').addEventListener('change', async () => {
  await chrome.storage.local.set({ matchOpacity: $('matchOpacity').checked });
  if ($('matchOpacity').checked) refreshWorkOps();
});
$('resetAppearance').addEventListener('click', resetAppearance);
$('exportCsv').addEventListener('click', exportCsv);
chrome.storage.onChanged.addListener((changes, area) => {
  if (area === 'local' && P.KEYS.some((k) => k in changes)) renderPreview();
});
matchMedia('(prefers-color-scheme: dark)').addEventListener('change', renderPreview);
$('editShortcuts').addEventListener('click', () => chrome.runtime.sendMessage({ cmd: 'open-shortcuts' }));

load();
