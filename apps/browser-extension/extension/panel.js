/*
 * WorkOps panel — runs in panel.html, either inside the in-page overlay iframe
 * (mode=overlay) or in a popup window fallback (mode=window).
 * All WorkOps calls go through background.js ({cmd:'api'}).
 */
(() => {
  'use strict';

  const M = globalThis.WorkOpsMeta;
  const P = globalThis.WorkOpsPrefs;
  const X = globalThis.WorkOpsExport;
  const $ = (id) => document.getElementById(id);

  const params = new URLSearchParams(location.search);
  const MODE = params.get('mode') === 'window' ? 'window' : 'overlay';
  const ORIGIN_TAB_ID = params.get('tabId') || '';
  const ORIGIN_WINDOW_ID = params.get('windowId') || '';
  const page = readMeta();

  const state = {
    view: params.get('view') === 'search' ? 'search' : 'add',
    folders: [],
    defaultFolderName: 'Browser',
    existing: null, // link already saved for this URL
    appliedExisting: false,
    saveAsNew: false,
    favorite: false,
    saving: false,
    results: [],
    recentStart: -1,
    selected: -1,
    searchSeq: 0,
    searchTimer: 0,
    connected: false,
  };

  // ---------------------------------------------------------------- bootstrap

  function readMeta() {
    try {
      const raw = decodeURIComponent(location.hash.slice(1));
      const m = raw ? JSON.parse(raw) : {};
      return {
        url: String(m.url || ''),
        title: String(m.title || ''),
        ogTitle: String(m.ogTitle || ''),
        siteName: String(m.siteName || ''),
        description: String(m.description || ''),
        favicon: String(m.favicon || ''),
      };
    } catch (_) {
      return { url: '', title: '', ogTitle: '', siteName: '', description: '', favicon: '' };
    }
  }

  async function init() {
    document.body.classList.add(`mode-${MODE}`);
    await applyAppearance();
    wireEvents();
    prefillForm();
    setView(state.view, { focus: true });
    observeHeight();
    post({ type: 'workops:ready' });
    await connect();
  }

  async function applyAppearance() {
    const stored = await chrome.storage.local.get(P.KEYS);
    const prefs = P.normalize(stored);
    const { palette, tint } = P.resolveTheme(prefs.theme, stored.workopsAppearance);
    document.body.dataset.theme = palette;
    // Inline on <body> so it wins over the palette's built-in --tint.
    if (tint) document.body.style.setProperty('--tint', tint);
    else document.body.style.removeProperty('--tint');
    document.documentElement.style.setProperty('--alpha', String(P.resolveOpacity(prefs, stored.workopsAppearance) / 100));
  }

  /** "Match WorkOps": fetch the current WorkOps colours and cache them for the next open. */
  async function refreshWorkOpsAppearance() {
    const { theme } = await chrome.storage.local.get('theme');
    if (P.normalize({ theme }).theme !== 'workops') return;
    const res = await api('GET', '/api/v1/appearance');
    if (res.ok && res.data) await chrome.storage.local.set({ workopsAppearance: res.data }); // onChanged re-applies
  }

  /** Loads folders + duplicate check (add view) and initial results (search view). */
  async function connect() {
    hideNotice();
    const folders = await api('GET', '/api/v1/folders');
    if (!folders.ok) return showProblem(folders);

    state.connected = true;
    refreshWorkOpsAppearance();
    state.folders = folders.data.folders || [];
    state.defaultFolderName = folders.data.defaultFolder || 'Browser';

    let existing = null;
    if (M.isWebUrl(page.url)) {
      const lookup = await api('GET', `/api/v1/links/lookup?url=${encodeURIComponent(page.url)}`);
      if (lookup.ok) existing = lookup.data.link || null;
    }
    state.existing = existing;
    await renderFolders();
    renderDuplicate();
    if (existing && !state.appliedExisting) {
      // Show the link's curated name/description rather than the raw page title.
      state.appliedExisting = true;
      applyExistingToForm();
    }
    if (state.view === 'search') runSearch($('q').value);
  }

  // ---------------------------------------------------------------- messaging helpers

  function api(method, path, body) {
    return chrome.runtime
      .sendMessage({ cmd: 'api', method, path, body })
      .catch(() => ({ ok: false, code: 'error', error: 'The extension was updated — reopen this panel.' }));
  }

  function post(msg) {
    if (MODE === 'overlay' && window.parent !== window) window.parent.postMessage(msg, '*');
  }

  function closePanel() {
    if (MODE === 'window') window.close();
    else post({ type: 'workops:close' });
  }

  function observeHeight() {
    if (MODE !== 'overlay') return;
    const panel = $('panel');
    const report = () => post({ type: 'workops:height', height: panel.getBoundingClientRect().height });
    new ResizeObserver(report).observe(panel);
    report();
  }

  // ---------------------------------------------------------------- notices

  function showProblem(res) {
    state.connected = false;
    const titles = {
      offline: 'WorkOps isn’t reachable',
      'not-paired': 'Connect to WorkOps',
      'bad-key': 'Pairing key rejected',
    };
    $('notice-title').textContent = titles[res.code] || 'Something went wrong';
    $('notice-body').textContent =
      res.code === 'not-paired'
        ? 'In WorkOps open Settings → Advanced → Browser Extension, copy the pairing key, and paste it into this extension’s options.'
        : res.error || 'Please try again.';
    $('notice-options').hidden = res.code === 'offline';
    $('notice').hidden = false;
    $('btn-save').disabled = true;
  }

  function hideNotice() {
    $('notice').hidden = true;
    $('btn-save').disabled = false;
  }

  // ---------------------------------------------------------------- views

  function setView(view, { focus } = {}) {
    state.view = view;
    for (const tab of document.querySelectorAll('.tab')) tab.setAttribute('aria-selected', String(tab.dataset.view === view));
    $('view-add').hidden = view !== 'add';
    $('view-search').hidden = view !== 'search';
    if (view === 'search' && state.connected && state.results.length === 0) runSearch($('q').value);
    if (focus) {
      requestAnimationFrame(() => {
        const el = view === 'search' ? $('q') : $('f-name');
        el.focus();
        if (view === 'add') el.select();
      });
    }
  }

  // ---------------------------------------------------------------- add view

  function prefillForm() {
    $('f-name').value = page.title || page.siteName || M.hostOf(page.url) || '';
    $('f-url').value = page.url;
    $('f-desc').value = page.description;
    renderChips();
  }

  function renderChips() {
    const box = $('name-chips');
    box.textContent = '';
    for (const suggestion of M.nameSuggestions(page, $('f-name').value)) {
      const chip = document.createElement('button');
      chip.type = 'button';
      chip.className = 'chip';
      chip.textContent = suggestion;
      chip.title = `Use “${suggestion}”`;
      chip.addEventListener('click', () => {
        $('f-name').value = suggestion;
        renderChips();
        $('f-name').focus();
      });
      box.appendChild(chip);
    }
  }

  async function renderFolders() {
    const select = $('f-folder');
    select.textContent = '';

    const defaultFolder = state.folders.find(
      (f) => f.path.toLowerCase() === state.defaultFolderName.toLowerCase()
    );
    if (!defaultFolder) {
      const opt = new Option(`${state.defaultFolderName} (new folder)`, '');
      select.add(opt);
    }
    for (const f of state.folders) select.add(new Option(f.path, String(f.id)));

    const { lastFolderId } = await chrome.storage.local.get('lastFolderId');
    const preferred =
      state.existing && state.existing.folderId != null
        ? String(state.existing.folderId)
        : lastFolderId != null && state.folders.some((f) => String(f.id) === String(lastFolderId))
          ? String(lastFolderId)
          : defaultFolder
            ? String(defaultFolder.id)
            : '';
    select.value = preferred;
  }

  function renderDuplicate() {
    const ex = state.existing;
    $('dup').hidden = !ex;
    if (!ex) return;

    $('dup').classList.toggle('as-new', state.saveAsNew);
    if (state.saveAsNew) {
      $('dup-text').textContent = 'Will save a second copy of this page.';
      $('dup-toggle').textContent = 'Update existing instead';
    } else {
      $('dup-text').textContent = `Already in WorkOps${ex.folderPath ? ` · ${ex.folderPath}` : ''} — saving updates it.`;
      $('dup-toggle').textContent = 'Save as new instead';
    }
    $('btn-save').textContent = state.saveAsNew ? 'Save' : 'Update';
  }

  function applyExistingToForm() {
    const ex = state.existing;
    if (!ex) return;
    $('f-name').value = ex.name || $('f-name').value;
    if (ex.description) $('f-desc').value = ex.description;
    setFavorite(!!ex.isFavorite);
    renderChips();
  }

  function setFavorite(on) {
    state.favorite = on;
    $('f-fav').setAttribute('aria-pressed', String(on));
  }

  async function save() {
    if (state.saving) return;
    const error = $('add-error');
    error.hidden = true;

    const url = $('f-url').value.trim();
    if (!M.isWebUrl(url)) {
      error.textContent = 'Only http:// and https:// pages can be saved.';
      error.hidden = false;
      $('f-url').focus();
      return;
    }
    const name = M.squash($('f-name').value) || M.hostOf(url);
    const folderValue = $('f-folder').value;
    const body = {
      name,
      url,
      description: $('f-desc').value.trim(),
      folderId: folderValue === '' ? null : Number(folderValue),
      isFavorite: state.favorite,
    };

    state.saving = true;
    $('btn-save').disabled = true;
    const updating = state.existing && !state.saveAsNew;
    const res = updating
      ? await api('PUT', `/api/v1/links/${state.existing.id}`, body)
      : await api('POST', '/api/v1/links', body);
    state.saving = false;
    $('btn-save').disabled = false;

    if (!res.ok) {
      if (res.code === 'offline' || res.code === 'bad-key' || res.code === 'not-paired') return showProblem(res);
      error.textContent = res.error || 'Could not save.';
      error.hidden = false;
      return;
    }

    const link = res.data.link;
    await chrome.storage.local.set({ lastFolderId: link.folderId });
    $('add-form').hidden = true;
    $('saved').hidden = false;
    $('saved-text').textContent = `${updating ? 'Updated' : 'Saved'} in ${link.folderPath || 'WorkOps'}`;
    setTimeout(closePanel, 950);
  }

  // ---------------------------------------------------------------- search view

  function scheduleSearch() {
    clearTimeout(state.searchTimer);
    state.searchTimer = setTimeout(() => runSearch($('q').value), 110);
  }

  async function runSearch(query) {
    const seq = ++state.searchSeq;
    query = query.trim();
    const [res, recent] = await Promise.all([
      api('GET', `/api/v1/links/search?limit=${query ? 25 : 5}&q=${encodeURIComponent(query)}`),
      query ? Promise.resolve(null) : api('GET', '/api/v1/links/recent?limit=8'),
    ]);
    if (seq !== state.searchSeq) return; // a newer keystroke won
    if (!res.ok) return showProblem(res);
    if (!state.connected) {
      state.connected = true;
      hideNotice();
    }
    const frequent = res.data.results || [];
    const added = recent && recent.ok ? recent.data.results || [] : [];
    state.recentStart = added.length ? frequent.length : -1;
    state.results = [...frequent, ...added];
    state.selected = state.results.length ? 0 : -1;
    renderResults(query.trim());
  }

  function renderResults(query) {
    const list = $('results');
    list.textContent = '';
    $('results-caption').textContent = !query && state.results.length && state.recentStart !== 0 ? 'Frequently used' : '';

    state.results.forEach((r, i) => {
      const li = document.createElement('li');
      if (i === state.recentStart) {
        const heading = document.createElement('li');
        heading.className = 'results-caption';
        heading.setAttribute('role', 'presentation');
        heading.textContent = 'Recently added';
        list.appendChild(heading);
      }
      const isRecent = state.recentStart >= 0 && i >= state.recentStart;
      li.className = isRecent ? 'result result-recent' : 'result';
      if (isRecent) li.setAttribute('aria-label', `Recently added: ${r.name}`);
      li.id = `r-${i}`;
      li.setAttribute('role', 'option');
      li.setAttribute('aria-selected', String(i === state.selected));
      li.title = r.url;

      const icon = document.createElement('img');
      icon.alt = '';
      icon.src = faviconFor(r.url);

      const name = document.createElement('div');
      name.className = 'r-name';
      appendHighlighted(name, r.name, query);

      const meta = document.createElement('div');
      meta.className = 'r-meta';
      appendHighlighted(meta, [M.hostOf(r.url), r.folderPath].filter(Boolean).join('  ·  '), query);

      li.append(icon, name, meta);
      if (r.isFavorite) {
        const star = document.createElement('span');
        star.className = 'r-star';
        star.textContent = '★';
        li.appendChild(star);
      }

      li.addEventListener('mousemove', () => select(i, false));
      li.addEventListener('click', (e) => openResult(i, M.dispositionFor(e)));
      li.addEventListener('auxclick', (e) => {
        if (e.button === 1) openResult(i, 'background');
      });
      list.appendChild(li);
    });

    const empty = $('results-empty');
    empty.hidden = state.results.length > 0;
    empty.textContent = query ? `No web links match “${query}”.` : 'No web links in WorkOps yet — save one from the Save page tab.';
    $('q').setAttribute('aria-activedescendant', state.selected >= 0 ? `r-${state.selected}` : '');
  }

  function appendHighlighted(el, text, query) {
    for (const seg of M.highlightSegments(text, query)) {
      if (seg.hit) {
        const mark = document.createElement('mark');
        mark.textContent = seg.text;
        el.appendChild(mark);
      } else {
        el.appendChild(document.createTextNode(seg.text));
      }
    }
  }

  function faviconFor(url) {
    return chrome.runtime.getURL(`/_favicon/?pageUrl=${encodeURIComponent(url)}&size=32`);
  }

  function select(index, scroll = true) {
    if (index < 0 || index >= state.results.length || index === state.selected) return;
    const prev = $(`r-${state.selected}`);
    if (prev) prev.setAttribute('aria-selected', 'false');
    state.selected = index;
    const cur = $(`r-${index}`);
    cur.setAttribute('aria-selected', 'true');
    $('q').setAttribute('aria-activedescendant', cur.id);
    if (scroll) cur.scrollIntoView({ block: 'nearest' });
  }

  async function openResult(index, disposition) {
    const r = state.results[index];
    if (!r) return;
    await chrome.runtime.sendMessage({
      cmd: 'open',
      url: r.url,
      disposition,
      tabId: ORIGIN_TAB_ID,
      windowId: ORIGIN_WINDOW_ID,
    });
    api('POST', `/api/v1/links/${r.id}/opened`); // usage stats; fire and forget
    if (disposition !== 'background') closePanel();
  }

  // ---------------------------------------------------------------- events

  // ---------------------------------------------------------------- export

  async function exportCsv() {
    const btn = $('btn-export');
    const status = $('export-status');
    btn.disabled = true;
    status.className = 'export-status';
    status.textContent = 'Exporting…';
    const result = await X.exportBookmarks(api, document);
    btn.disabled = false;
    status.textContent = X.summary(result);
    status.classList.add(result.ok ? 'ok' : 'bad');
    if (!result.ok && ['offline', 'not-paired', 'bad-key'].includes(result.code)) showProblem(result);
  }

  function wireEvents() {
    for (const tab of document.querySelectorAll('.tab')) {
      tab.addEventListener('click', () => setView(tab.dataset.view, { focus: true }));
    }
    $('btn-close').addEventListener('click', closePanel);
    $('btn-cancel').addEventListener('click', closePanel);
    $('btn-options').addEventListener('click', () => chrome.runtime.sendMessage({ cmd: 'open-options' }));
    $('notice-options').addEventListener('click', () => chrome.runtime.sendMessage({ cmd: 'open-options' }));
    $('notice-retry').addEventListener('click', connect);

    $('add-form').addEventListener('submit', (e) => {
      e.preventDefault();
      save();
    });
    $('f-name').addEventListener('input', renderChips);
    $('f-fav').addEventListener('click', () => setFavorite(!state.favorite));
    $('dup-toggle').addEventListener('click', () => {
      state.saveAsNew = !state.saveAsNew;
      renderDuplicate();
    });

    $('btn-export').addEventListener('click', exportCsv);
    chrome.storage.onChanged.addListener((changes, area) => {
      if (area === 'local' && P.KEYS.some((k) => k in changes)) applyAppearance();
    });

    $('q').addEventListener('input', scheduleSearch);
    $('q').addEventListener('keydown', (e) => {
      if (e.key === 'ArrowDown') {
        e.preventDefault();
        select(Math.min(state.selected + 1, state.results.length - 1));
      } else if (e.key === 'ArrowUp') {
        e.preventDefault();
        select(Math.max(state.selected - 1, 0));
      } else if (e.key === 'Enter' && state.selected >= 0) {
        e.preventDefault();
        openResult(state.selected, M.dispositionFor(e));
      }
    });

    document.addEventListener('keydown', (e) => {
      if (e.key === 'Escape') {
        e.preventDefault();
        closePanel();
      } else if (e.key === 'Enter' && (e.ctrlKey || e.metaKey) && state.view === 'add') {
        e.preventDefault();
        save();
      }
    });

    // Overlay host asks to switch tabs when the other shortcut is pressed while open.
    window.addEventListener('message', (e) => {
      if (e.source !== window.parent || !e.data || e.data.type !== 'workops:view') return;
      setView(e.data.view === 'search' ? 'search' : 'add', { focus: true });
    });
  }

  init();
})();
