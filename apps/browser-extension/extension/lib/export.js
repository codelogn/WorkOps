/*
 * "Export bookmarks to CSV": asks WorkOps (through background.js) for the CSV and saves it as a
 * download. Used by the panel's Search tab and by the options page.
 * Exposed as globalThis.WorkOpsExport in the browser and module.exports in Node (tests).
 */
(function (root, factory) {
  const api = factory();
  if (typeof module === 'object' && module.exports) module.exports = api;
  else root.WorkOpsExport = api;
})(typeof globalThis !== 'undefined' ? globalThis : this, function () {
  'use strict';

  const FALLBACK_NAME = 'workops-bookmarks.csv';

  /** Keeps the server's suggested name but strips anything that could act as a path. */
  function safeFileName(name) {
    let n = String(name || '').replace(/[\\/:*?"<>|\u0000-\u001f]+/g, '-').replace(/^[.\s-]+/, '').trim();
    if (!n) return FALLBACK_NAME;
    if (!/\.csv$/i.test(n)) n += '.csv';
    return n.length > 120 ? FALLBACK_NAME : n;
  }

  /**
   * @param {(method:string, path:string) => Promise<{ok:boolean, data?:any, error?:string, code?:string}>} callApi
   * @param {Document} doc
   * @returns {Promise<{ok:true, count:number, fileName:string} | {ok:false, error:string, code?:string}>}
   */
  async function exportBookmarks(callApi, doc) {
    const res = await callApi('GET', '/api/v1/links/export');
    if (!res || !res.ok) return { ok: false, error: (res && res.error) || 'WorkOps did not respond.', code: res && res.code };

    const data = res.data || {};
    if (typeof data.csv !== 'string') return { ok: false, error: 'WorkOps returned an unexpected response.' };

    const fileName = safeFileName(data.fileName);
    // The BOM makes Excel read the file as UTF-8 (names with accents, emoji, CJK).
    const blob = new Blob(['\uFEFF' + data.csv], { type: 'text/csv;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = doc.createElement('a');
    a.href = url;
    a.download = fileName;
    a.style.display = 'none';
    doc.body.appendChild(a);
    a.click();
    a.remove();
    const timer = setTimeout(() => URL.revokeObjectURL(url), 10000);
    if (timer && typeof timer.unref === 'function') timer.unref(); // Node tests only
    return { ok: true, count: Number(data.count) || 0, fileName };
  }

  function summary(result) {
    if (!result.ok) return result.error;
    return result.count === 1 ? `Exported 1 bookmark to ${result.fileName}` : `Exported ${result.count} bookmarks to ${result.fileName}`;
  }

  return { exportBookmarks, safeFileName, summary };
});
