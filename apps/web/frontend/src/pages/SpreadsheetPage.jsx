import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { ArrowLeft, Download, Plus, Trash2 } from 'lucide-react';
import { linksAPI } from '../api/client';

const AUTOSAVE_MS = 800;
const DEFAULT_COLS = 26;
const DEFAULT_ROWS = 50;

function newSheetId() {
  if (typeof crypto !== 'undefined' && crypto.randomUUID) {
    return crypto.randomUUID().replace(/-/g, '');
  }
  return Array.from({ length: 32 }, () => Math.floor(Math.random() * 16).toString(16)).join('');
}

function createDefaultSheet(name = 'Sheet1') {
  return {
    id: newSheetId(),
    name,
    cells: [],
    columnCount: DEFAULT_COLS,
    rowCount: DEFAULT_ROWS,
  };
}

function createDefaultConfig() {
  const sheet = createDefaultSheet('Sheet1');
  return { sheets: [sheet], activeSheetId: sheet.id };
}

/** Parse SpreadsheetConfig JSON (mirrors C# SpreadsheetConfig.FromJson). */
export function parseConfig(json) {
  if (!json || !String(json).trim()) return createDefaultConfig();
  try {
    const config = typeof json === 'string' ? JSON.parse(json) : json;
    if (!config || typeof config !== 'object') return createDefaultConfig();
    const sheets = Array.isArray(config.sheets) ? config.sheets : [];
    if (sheets.length === 0) return createDefaultConfig();
    const normalized = sheets.map((s, i) => ({
      id: s.id || newSheetId(),
      name: s.name || `Sheet${i + 1}`,
      cells: Array.isArray(s.cells) ? s.cells.filter((c) => c && typeof c === 'object') : [],
      columnCount: s.columnCount >= 1 ? s.columnCount : DEFAULT_COLS,
      rowCount: s.rowCount >= 1 ? s.rowCount : DEFAULT_ROWS,
    }));
    let activeSheetId = config.activeSheetId;
    if (!activeSheetId || !normalized.some((s) => s.id === activeSheetId)) {
      activeSheetId = normalized[0].id;
    }
    return { sheets: normalized, activeSheetId };
  } catch {
    return createDefaultConfig();
  }
}

/** Drop empty cell values (whitespace-only kept) — mirrors CompactEmptyCells. */
export function compactConfig(config) {
  return {
    ...config,
    sheets: (config.sheets || []).map((sheet) => ({
      ...sheet,
      cells: (sheet.cells || []).filter((c) => c.value != null && c.value !== ''),
    })),
  };
}

/** Mirrors C# SpreadsheetConfig.GetSearchText. */
export function deriveSearchText(config) {
  const parts = [];
  for (const sheet of config.sheets || []) {
    for (const cell of sheet.cells || []) {
      if (cell?.value?.trim()) parts.push(cell.value.trim());
    }
  }
  return parts.length ? parts.join('\n') : null;
}

/** Excel-style column letters (0 → A, 25 → Z, 26 → AA). */
export function columnLetter(index) {
  if (index < 0) return '?';
  let n = index;
  let result = '';
  do {
    result = String.fromCharCode(65 + (n % 26)) + result;
    n = Math.floor(n / 26) - 1;
  } while (n >= 0);
  return result;
}

function cellsToMap(cells) {
  const map = new Map();
  for (const cell of cells || []) {
    if (cell?.value == null || cell.value === '') continue;
    map.set(`${cell.r},${cell.c}`, cell.value);
  }
  return map;
}

function mapToCells(map) {
  const cells = [];
  for (const [key, value] of map) {
    if (value == null || value === '') continue;
    const [r, c] = key.split(',').map(Number);
    cells.push({ r, c, value });
  }
  cells.sort((a, b) => a.r - b.r || a.c - b.c);
  return cells;
}

function escapeCsvField(value) {
  const s = value == null ? '' : String(value);
  if (/[",\r\n]/.test(s)) return `"${s.replace(/"/g, '""')}"`;
  return s;
}

function sheetToCsv(sheet) {
  const map = cellsToMap(sheet.cells);
  const rows = sheet.rowCount || DEFAULT_ROWS;
  const cols = sheet.columnCount || DEFAULT_COLS;
  const lines = [];
  for (let r = 0; r < rows; r++) {
    const row = [];
    for (let c = 0; c < cols; c++) {
      row.push(escapeCsvField(map.get(`${r},${c}`) ?? ''));
    }
    lines.push(row.join(','));
  }
  return lines.join('\r\n');
}

const chrome = {
  page: { display: 'flex', flexDirection: 'column', height: '100vh', background: '#0f0f12', color: '#fafafa' },
  bar: {
    display: 'flex', alignItems: 'center', gap: 12, padding: '8px 12px',
    borderBottom: '1px solid #27272a', background: '#18181b', flexShrink: 0,
  },
  formula: {
    display: 'flex', alignItems: 'center', gap: 8, padding: '6px 12px',
    borderBottom: '1px solid #27272a', background: '#141416', flexShrink: 0,
  },
  formulaInput: {
    flex: 1, background: '#09090b', border: '1px solid #3f3f46', borderRadius: 4,
    color: '#fafafa', padding: '4px 8px', fontSize: 13, fontFamily: 'inherit',
  },
  gridWrap: { flex: 1, overflow: 'auto', background: '#fff', position: 'relative' },
  table: { borderCollapse: 'collapse', tableLayout: 'fixed', minWidth: '100%' },
  corner: {
    position: 'sticky', top: 0, left: 0, zIndex: 3, width: 48, minWidth: 48,
    background: '#f4f4f5', border: '1px solid #d4d4d8', color: '#71717a', fontSize: 11,
  },
  colHead: {
    position: 'sticky', top: 0, zIndex: 2, width: 100, minWidth: 100,
    background: '#f4f4f5', border: '1px solid #d4d4d8', color: '#52525b',
    fontSize: 11, fontWeight: 600, textAlign: 'center', padding: '4px 0', userSelect: 'none',
  },
  rowHead: {
    position: 'sticky', left: 0, zIndex: 1, width: 48, minWidth: 48,
    background: '#f4f4f5', border: '1px solid #d4d4d8', color: '#52525b',
    fontSize: 11, fontWeight: 600, textAlign: 'center', userSelect: 'none',
  },
  cell: {
    border: '1px solid #e4e4e7', width: 100, minWidth: 100, maxWidth: 100,
    height: 28, padding: '2px 6px', fontSize: 13, color: '#18181b',
    whiteSpace: 'pre-wrap', overflow: 'hidden', textOverflow: 'ellipsis',
    verticalAlign: 'middle', cursor: 'cell', background: '#fff',
  },
  tabs: {
    display: 'flex', alignItems: 'center', gap: 4, padding: '6px 8px',
    borderTop: '1px solid #27272a', background: '#18181b', flexShrink: 0, overflowX: 'auto',
  },
  tab: {
    padding: '4px 12px', borderRadius: 4, border: '1px solid #3f3f46',
    background: '#27272a', color: '#a1a1aa', fontSize: 12, cursor: 'pointer',
    whiteSpace: 'nowrap',
  },
  tabActive: {
    background: '#3f3f46', color: '#fafafa', borderColor: '#71717a',
  },
};

export default function SpreadsheetPage() {
  const { linkId } = useParams();
  const [link, setLink] = useState(null);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  const [saveStatus, setSaveStatus] = useState('saved');
  const [config, setConfig] = useState(null);
  const [sel, setSel] = useState({ r: 0, c: 0 });
  const [editing, setEditing] = useState(false);
  const [editValue, setEditValue] = useState('');
  const [renamingId, setRenamingId] = useState(null);
  const [renameValue, setRenameValue] = useState('');

  const configRef = useRef(null);
  const dirtyRef = useRef(false);
  const saveTimerRef = useRef(null);
  const editInputRef = useRef(null);
  const gridRef = useRef(null);

  const activeSheet = useMemo(() => {
    if (!config) return null;
    return config.sheets.find((s) => s.id === config.activeSheetId) || config.sheets[0] || null;
  }, [config]);

  const cellMap = useMemo(() => cellsToMap(activeSheet?.cells), [activeSheet]);

  const getCellValue = useCallback((r, c) => cellMap.get(`${r},${c}`) ?? '', [cellMap]);

  const selectedValue = activeSheet ? getCellValue(sel.r, sel.c) : '';

  const persistConfig = useCallback((next) => {
    configRef.current = next;
    setConfig(next);
    dirtyRef.current = true;
    setSaveStatus('unsaved');
    if (saveTimerRef.current) clearTimeout(saveTimerRef.current);
    saveTimerRef.current = setTimeout(async () => {
      const toSave = compactConfig(configRef.current);
      const json = JSON.stringify(toSave);
      const searchText = deriveSearchText(toSave);
      setSaveStatus('saving');
      try {
        const res = await linksAPI.update(linkId, {
          spreadsheet_config_json: json,
          spreadsheet_search_text: searchText,
        });
        setLink(res.data.link);
        dirtyRef.current = false;
        setSaveStatus('saved');
      } catch (err) {
        console.error('Spreadsheet save failed', err);
        setSaveStatus('unsaved');
      }
    }, AUTOSAVE_MS);
  }, [linkId]);

  const updateActiveSheet = useCallback((mutator) => {
    const current = configRef.current;
    if (!current) return;
    const sheets = current.sheets.map((sheet) => {
      if (sheet.id !== current.activeSheetId) return sheet;
      return mutator(sheet);
    });
    persistConfig({ ...current, sheets });
  }, [persistConfig]);

  const setCellValue = useCallback((r, c, value) => {
    updateActiveSheet((sheet) => {
      const map = cellsToMap(sheet.cells);
      if (value == null || value === '') map.delete(`${r},${c}`);
      else map.set(`${r},${c}`, value);
      let rowCount = sheet.rowCount;
      let columnCount = sheet.columnCount;
      if (value != null && value !== '') {
        rowCount = Math.max(rowCount, r + 1);
        columnCount = Math.max(columnCount, c + 1);
      }
      return { ...sheet, cells: mapToCells(map), rowCount, columnCount };
    });
  }, [updateActiveSheet]);

  const commitEdit = useCallback((move) => {
    if (!editing) return;
    setCellValue(sel.r, sel.c, editValue);
    setEditing(false);
    const maxR = (activeSheet?.rowCount || DEFAULT_ROWS) - 1;
    const maxC = (activeSheet?.columnCount || DEFAULT_COLS) - 1;
    if (move === 'down') setSel((s) => ({ r: Math.min(maxR, s.r + 1), c: s.c }));
    else if (move === 'up') setSel((s) => ({ r: Math.max(0, s.r - 1), c: s.c }));
    else if (move === 'right') setSel((s) => ({ r: s.r, c: Math.min(maxC, s.c + 1) }));
    else if (move === 'left') setSel((s) => ({ r: s.r, c: Math.max(0, s.c - 1) }));
  }, [editing, editValue, sel, setCellValue, activeSheet]);

  const startEdit = useCallback((initial) => {
    setEditValue(initial !== undefined ? initial : getCellValue(sel.r, sel.c));
    setEditing(true);
  }, [getCellValue, sel]);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      setLoading(true);
      setError('');
      try {
        const res = await linksAPI.get(linkId);
        const lnk = res.data.link;
        if (cancelled) return;
        if (lnk.type !== 19) {
          setError('This link is not a Spreadsheet.');
          setLoading(false);
          return;
        }
        const parsed = parseConfig(lnk.spreadsheet_config_json);
        configRef.current = parsed;
        setConfig(parsed);
        setLink(lnk);
        setSaveStatus('saved');
      } catch (err) {
        if (!cancelled) setError(err.response?.data?.error || 'Failed to load spreadsheet');
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => {
      cancelled = true;
      if (saveTimerRef.current) clearTimeout(saveTimerRef.current);
    };
  }, [linkId]);

  useEffect(() => {
    if (editing) {
      editInputRef.current?.focus();
      editInputRef.current?.select();
    } else {
      gridRef.current?.focus();
    }
  }, [editing, sel]);

  // Flush pending save on unmount / navigation
  useEffect(() => () => {
    if (saveTimerRef.current) clearTimeout(saveTimerRef.current);
    if (dirtyRef.current && configRef.current) {
      const toSave = compactConfig(configRef.current);
      linksAPI.update(linkId, {
        spreadsheet_config_json: JSON.stringify(toSave),
        spreadsheet_search_text: deriveSearchText(toSave),
      }).catch(() => {});
    }
  }, [linkId]);

  const onGridKeyDown = (e) => {
    if (!activeSheet) return;
    const rows = activeSheet.rowCount;
    const cols = activeSheet.columnCount;

    if (editing) {
      if (e.key === 'Enter' && !e.shiftKey) {
        e.preventDefault();
        commitEdit('down');
      } else if (e.key === 'Tab') {
        e.preventDefault();
        commitEdit(e.shiftKey ? 'left' : 'right');
      } else if (e.key === 'Escape') {
        e.preventDefault();
        setEditing(false);
      }
      return;
    }

    if (e.key === 'Enter') {
      e.preventDefault();
      startEdit();
      return;
    }
    if (e.key === 'F2') {
      e.preventDefault();
      startEdit();
      return;
    }
    if (e.key === 'Tab') {
      e.preventDefault();
      setSel((s) => ({
        r: s.r,
        c: e.shiftKey ? Math.max(0, s.c - 1) : Math.min(cols - 1, s.c + 1),
      }));
      return;
    }
    if (e.key === 'Delete' || e.key === 'Backspace') {
      e.preventDefault();
      if (e.key === 'Backspace') startEdit('');
      else setCellValue(sel.r, sel.c, '');
      return;
    }
    if (e.key === 'ArrowUp') {
      e.preventDefault();
      setSel((s) => ({ r: Math.max(0, s.r - 1), c: s.c }));
      return;
    }
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setSel((s) => ({ r: Math.min(rows - 1, s.r + 1), c: s.c }));
      return;
    }
    if (e.key === 'ArrowLeft') {
      e.preventDefault();
      setSel((s) => ({ r: s.r, c: Math.max(0, s.c - 1) }));
      return;
    }
    if (e.key === 'ArrowRight') {
      e.preventDefault();
      setSel((s) => ({ r: s.r, c: Math.min(cols - 1, s.c + 1) }));
      return;
    }
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'c') {
      e.preventDefault();
      navigator.clipboard?.writeText(getCellValue(sel.r, sel.c));
      return;
    }
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'v') {
      e.preventDefault();
      navigator.clipboard?.readText().then((text) => {
        if (text == null) return;
        const lines = text.replace(/\r\n/g, '\n').replace(/\r/g, '\n').split('\n');
        if (lines.length === 1 && !lines[0].includes('\t')) {
          setCellValue(sel.r, sel.c, lines[0]);
          return;
        }
        updateActiveSheet((sheet) => {
          const map = cellsToMap(sheet.cells);
          let maxR = sheet.rowCount;
          let maxC = sheet.columnCount;
          lines.forEach((line, ri) => {
            if (ri === lines.length - 1 && line === '') return;
            const parts = line.split('\t');
            parts.forEach((val, ci) => {
              const r = sel.r + ri;
              const c = sel.c + ci;
              if (val === '') map.delete(`${r},${c}`);
              else map.set(`${r},${c}`, val);
              maxR = Math.max(maxR, r + 1);
              maxC = Math.max(maxC, c + 1);
            });
          });
          return { ...sheet, cells: mapToCells(map), rowCount: maxR, columnCount: maxC };
        });
      }).catch(() => {});
      return;
    }
    if (e.key.length === 1 && !e.ctrlKey && !e.metaKey && !e.altKey) {
      e.preventDefault();
      startEdit(e.key);
    }
  };

  const selectSheet = (id) => {
    if (editing) commitEdit(null);
    persistConfig({ ...configRef.current, activeSheetId: id });
    setSel({ r: 0, c: 0 });
  };

  const addSheet = () => {
    const current = configRef.current;
    const n = current.sheets.length + 1;
    const sheet = createDefaultSheet(`Sheet${n}`);
    persistConfig({
      sheets: [...current.sheets, sheet],
      activeSheetId: sheet.id,
    });
    setSel({ r: 0, c: 0 });
  };

  const deleteSheet = (id) => {
    const current = configRef.current;
    if (current.sheets.length <= 1) {
      alert('Cannot delete the last sheet.');
      return;
    }
    if (!confirm('Delete this sheet?')) return;
    const sheets = current.sheets.filter((s) => s.id !== id);
    const activeSheetId = current.activeSheetId === id ? sheets[0].id : current.activeSheetId;
    persistConfig({ sheets, activeSheetId });
    setSel({ r: 0, c: 0 });
  };

  const commitRename = () => {
    if (!renamingId) return;
    const name = renameValue.trim() || 'Sheet';
    const current = configRef.current;
    persistConfig({
      ...current,
      sheets: current.sheets.map((s) => (s.id === renamingId ? { ...s, name } : s)),
    });
    setRenamingId(null);
  };

  const exportCsv = () => {
    if (!activeSheet) return;
    const csv = sheetToCsv(activeSheet);
    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8' });
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `${(link?.name || activeSheet.name || 'sheet').replace(/[^\w\-]+/g, '_')}.csv`;
    a.click();
    URL.revokeObjectURL(a.href);
  };

  if (loading) {
    return <div className="loading-page"><div className="spinner" /><span>Loading spreadsheet…</span></div>;
  }

  if (error) {
    return (
      <div className="loading-page" style={{ flexDirection: 'column', gap: 12 }}>
        <div className="login-error">{error}</div>
        <Link to="/links" className="btn btn-ghost"><ArrowLeft size={14} /> Back to Links</Link>
      </div>
    );
  }

  if (!config || !activeSheet) return null;

  const rows = activeSheet.rowCount;
  const cols = activeSheet.columnCount;

  return (
    <div style={chrome.page}>
      <div style={chrome.bar}>
        <Link to="/links" className="btn btn-ghost btn-sm"><ArrowLeft size={14} /> Links</Link>
        <strong style={{ color: '#fafafa', fontSize: 14 }}>{link?.name || 'Spreadsheet'}</strong>
        <button type="button" className="btn btn-ghost btn-sm" onClick={exportCsv} title="Export active sheet as CSV">
          <Download size={14} /> CSV
        </button>
        <span style={{ marginLeft: 'auto', fontSize: 12, color: '#a1a1aa' }}>
          {saveStatus === 'saving' ? 'Saving…' : saveStatus === 'saved' ? '✓ Saved' : '● Unsaved'}
        </span>
      </div>

      <div style={chrome.formula}>
        <span style={{ fontSize: 12, color: '#a1a1aa', minWidth: 48, fontFamily: 'ui-monospace, monospace' }}>
          {columnLetter(sel.c)}{sel.r + 1}
        </span>
        <input
          style={chrome.formulaInput}
          value={editing ? editValue : selectedValue}
          onChange={(e) => {
            if (!editing) startEdit(e.target.value);
            else setEditValue(e.target.value);
          }}
          onFocus={() => { if (!editing) startEdit(); }}
          onKeyDown={(e) => {
            if (e.key === 'Enter') {
              e.preventDefault();
              commitEdit('down');
            } else if (e.key === 'Escape') {
              setEditing(false);
            }
          }}
          aria-label="Cell value"
        />
      </div>

      <div
        ref={gridRef}
        style={chrome.gridWrap}
        tabIndex={0}
        onKeyDown={onGridKeyDown}
        role="grid"
        aria-label="Spreadsheet grid"
      >
        <table style={chrome.table}>
          <thead>
            <tr>
              <th style={chrome.corner} />
              {Array.from({ length: cols }, (_, c) => (
                <th key={c} style={chrome.colHead}>{columnLetter(c)}</th>
              ))}
            </tr>
          </thead>
          <tbody>
            {Array.from({ length: rows }, (_, r) => (
              <tr key={r}>
                <th style={chrome.rowHead}>{r + 1}</th>
                {Array.from({ length: cols }, (_, c) => {
                  const isSel = sel.r === r && sel.c === c;
                  const isEdit = isSel && editing;
                  const value = getCellValue(r, c);
                  return (
                    <td
                      key={c}
                      role="gridcell"
                      style={{
                        ...chrome.cell,
                        outline: isSel ? '2px solid #2563eb' : undefined,
                        outlineOffset: -2,
                        background: isSel ? '#eff6ff' : '#fff',
                        padding: isEdit ? 0 : chrome.cell.padding,
                      }}
                      onClick={() => {
                        if (editing && !(sel.r === r && sel.c === c)) commitEdit(null);
                        setSel({ r, c });
                      }}
                      onDoubleClick={() => {
                        setSel({ r, c });
                        startEdit();
                      }}
                    >
                      {isEdit ? (
                        <input
                          ref={editInputRef}
                          value={editValue}
                          onChange={(e) => setEditValue(e.target.value)}
                          onBlur={() => commitEdit(null)}
                          style={{
                            width: '100%', height: '100%', border: 'none', outline: 'none',
                            padding: '2px 6px', fontSize: 13, background: '#fff', boxSizing: 'border-box',
                          }}
                        />
                      ) : (
                        value
                      )}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div style={chrome.tabs}>
        {config.sheets.map((sheet) => (
          <div key={sheet.id} style={{ display: 'flex', alignItems: 'center', gap: 2 }}>
            {renamingId === sheet.id ? (
              <input
                autoFocus
                value={renameValue}
                onChange={(e) => setRenameValue(e.target.value)}
                onBlur={commitRename}
                onKeyDown={(e) => {
                  if (e.key === 'Enter') commitRename();
                  if (e.key === 'Escape') setRenamingId(null);
                }}
                style={{ ...chrome.tab, ...chrome.tabActive, width: 100 }}
              />
            ) : (
              <button
                type="button"
                style={{
                  ...chrome.tab,
                  ...(sheet.id === config.activeSheetId ? chrome.tabActive : {}),
                }}
                onClick={() => selectSheet(sheet.id)}
                onDoubleClick={() => {
                  setRenamingId(sheet.id);
                  setRenameValue(sheet.name);
                }}
                title="Double-click to rename"
              >
                {sheet.name}
              </button>
            )}
            {config.sheets.length > 1 && (
              <button
                type="button"
                className="btn btn-ghost btn-sm"
                style={{ padding: 4, color: '#a1a1aa' }}
                title="Delete sheet"
                onClick={() => deleteSheet(sheet.id)}
              >
                <Trash2 size={12} />
              </button>
            )}
          </div>
        ))}
        <button type="button" className="btn btn-ghost btn-sm" onClick={addSheet} title="Add sheet">
          <Plus size={14} />
        </button>
      </div>
    </div>
  );
}
