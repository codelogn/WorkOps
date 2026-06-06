import { useState, useEffect, useRef } from 'react';
import { settingsAPI, syncAPI } from '../api/client';
import { Save, RefreshCw, Trash2, AlertTriangle, Download, Upload, Settings, Database, Info, Sliders } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

const SECTIONS = [
  { id: 'settings', label: 'App Settings', icon: Sliders, group: 'General' },
  { id: 'about', label: 'About', icon: Info, group: 'General' },
  { id: 'import-export', label: 'Import / Export', icon: Download, group: 'Data Management' },
  { id: 'danger', label: 'Danger Zone', icon: AlertTriangle, group: 'Data Management' },
];

export default function SettingsPage() {
  const [activeSection, setActiveSection] = useState('settings');
  const [settings, setSettings] = useState([]);
  const [loading, setLoading] = useState(true);
  const [editValues, setEditValues] = useState({});
  const [saving, setSaving] = useState({});
  const [wiping, setWiping] = useState(false);
  const [wipeConfirm, setWipeConfirm] = useState(false);
  const [wipeResult, setWipeResult] = useState(null);
  const [exporting, setExporting] = useState(false);
  const [importing, setImporting] = useState(false);
  const [importResult, setImportResult] = useState(null);
  const fileInputRef = useRef(null);

  const fetchSettings = () => {
    setLoading(true);
    settingsAPI.list().then(r => {
      const data = r.data;
      const list = Array.isArray(data) ? data : data.settings || [];
      setSettings(list);
      const vals = {};
      list.forEach(s => { vals[s.key] = s.value; });
      setEditValues(vals);
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetchSettings, []);

  const handleSave = async (key) => {
    setSaving({ ...saving, [key]: true });
    try {
      await settingsAPI.set(key, editValues[key]);
    } catch (err) {
      alert(err.response?.data?.error || 'Failed to save setting');
    } finally {
      setSaving({ ...saving, [key]: false });
    }
  };

  const handleWipeAllData = async () => {
    setWiping(true);
    setWipeResult(null);
    try {
      const res = await syncAPI.wipeAllData();
      setWipeResult({ success: true, deleted: res.data.deleted });
      setWipeConfirm(false);
      fetchSettings();
    } catch (err) {
      setWipeResult({ success: false, error: err.response?.data?.error || 'Wipe failed' });
    } finally {
      setWiping(false);
    }
  };

  const handleExport = async () => {
    setExporting(true);
    try {
      const res = await syncAPI.exportData();
      const blob = new Blob([JSON.stringify(res.data, null, 2)], { type: 'application/json' });
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `winwork-export-${new Date().toISOString().slice(0, 10)}.json`;
      document.body.appendChild(a);
      a.click();
      document.body.removeChild(a);
      URL.revokeObjectURL(url);
    } catch (err) {
      alert(err.response?.data?.error || 'Export failed');
    } finally {
      setExporting(false);
    }
  };

  const handleImportFile = async (e) => {
    const file = e.target.files?.[0];
    if (!file) return;
    
    setImporting(true);
    setImportResult(null);
    try {
      const text = await file.text();
      const data = JSON.parse(text);
      
      if (!data.export) {
        setImportResult({ success: false, error: 'Invalid file format. Expected a WinWork export JSON file.' });
        return;
      }
      
      const res = await syncAPI.importData(data);
      setImportResult({ success: true, results: res.data.results });
      fetchSettings();
    } catch (err) {
      if (err instanceof SyntaxError) {
        setImportResult({ success: false, error: 'Invalid JSON file' });
      } else {
        setImportResult({ success: false, error: err.response?.data?.error || 'Import failed' });
      }
    } finally {
      setImporting(false);
      if (fileInputRef.current) fileInputRef.current.value = '';
    }
  };

  // Group sections by group name
  const groups = {};
  SECTIONS.forEach(s => {
    if (!groups[s.group]) groups[s.group] = [];
    groups[s.group].push(s);
  });

  const renderContent = () => {
    switch (activeSection) {
      case 'settings':
        return (
          <>
            <h2>App Settings</h2>
            <div className="section-desc">Key-value configuration synced from WinWork desktop</div>
            <AppDataBanner />
            {loading ? <div className="loading-page"><div className="spinner" /></div> : (
              settings.length === 0 ? (
                <p style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No settings found</p>
              ) : (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 0 }}>
                  {settings.map(s => (
                    <div key={s.key} style={{ display: 'flex', alignItems: 'center', gap: 12, padding: '14px 0', borderBottom: '1px solid #1e1f2a' }}>
                      <div style={{ minWidth: 200 }}>
                        <div style={{ fontWeight: 500, fontSize: '0.9rem' }}>{s.key}</div>
                        {s.description && <div className="text-sm text-muted">{s.description}</div>}
                      </div>
                      <input className="form-input" style={{ flex: 1 }} value={editValues[s.key] || ''}
                        onChange={e => setEditValues({ ...editValues, [s.key]: e.target.value })} />
                      <button className="btn btn-primary btn-sm" onClick={() => handleSave(s.key)} disabled={saving[s.key]}>
                        <Save size={14} /> {saving[s.key] ? '...' : 'Save'}
                      </button>
                    </div>
                  ))}
                </div>
              )
            )}
          </>
        );

      case 'about':
        return (
          <>
            <h2>About</h2>
            <div className="section-desc">WinWork Web Application</div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 16, marginTop: 8 }}>
              <div style={{ padding: 20, background: '#1a1b23', borderRadius: 10, border: '1px solid #27272a' }}>
                <div style={{ fontSize: '1.3rem', fontWeight: 700, color: '#60a5fa', marginBottom: 8 }}>⚡ WinWork</div>
                <div className="text-sm text-muted" style={{ lineHeight: 1.8 }}>
                  WinWork Web is the companion web interface for the WinWork desktop application.
                  It provides access to your links, tags, applications, notifications, and settings
                  synced from the WinWork Windows app.
                </div>
              </div>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
                <div style={{ padding: 16, background: '#1a1b23', borderRadius: 8, border: '1px solid #27272a' }}>
                  <div className="text-sm text-muted">Platform</div>
                  <div style={{ fontWeight: 500, marginTop: 4 }}>React + Flask</div>
                </div>
                <div style={{ padding: 16, background: '#1a1b23', borderRadius: 8, border: '1px solid #27272a' }}>
                  <div className="text-sm text-muted">Database</div>
                  <div style={{ fontWeight: 500, marginTop: 4 }}>MySQL 8.0</div>
                </div>
                <div style={{ padding: 16, background: '#1a1b23', borderRadius: 8, border: '1px solid #27272a' }}>
                  <div className="text-sm text-muted">Desktop App</div>
                  <div style={{ fontWeight: 500, marginTop: 4 }}>.NET 9 / WPF</div>
                </div>
                <div style={{ padding: 16, background: '#1a1b23', borderRadius: 8, border: '1px solid #27272a' }}>
                  <div className="text-sm text-muted">Desktop DB</div>
                  <div style={{ fontWeight: 500, marginTop: 4 }}>SQLite</div>
                </div>
              </div>
            </div>
          </>
        );

      case 'import-export':
        return (
          <>
            <h2>Import / Export</h2>
            <div className="section-desc">Transfer your WinWork data as JSON files</div>

            {/* Export */}
            <div style={{ padding: 20, background: '#1a1b23', borderRadius: 10, border: '1px solid #27272a', marginBottom: 16 }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 16 }}>
                <div>
                  <div style={{ fontWeight: 600, fontSize: '0.95rem' }}>Export Data</div>
                  <div className="text-sm text-muted" style={{ marginTop: 4 }}>
                    Download all your data (links, tags, apps, settings, etc.) as a JSON file.
                  </div>
                </div>
                <button className="btn btn-primary" onClick={handleExport} disabled={exporting} style={{ flexShrink: 0 }}>
                  <Download size={14} /> {exporting ? 'Exporting...' : 'Export JSON'}
                </button>
              </div>
            </div>

            {/* Import */}
            <div style={{ padding: 20, background: '#1a1b23', borderRadius: 10, border: '1px solid #27272a' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 16 }}>
                <div>
                  <div style={{ fontWeight: 600, fontSize: '0.95rem' }}>Import Data</div>
                  <div className="text-sm text-muted" style={{ marginTop: 4 }}>
                    Upload a WinWork JSON export file. <strong style={{ color: '#fca5a5' }}>This will replace all existing data.</strong>
                  </div>
                </div>
                <div style={{ flexShrink: 0, display: 'flex', alignItems: 'center', gap: 8 }}>
                  <input type="file" accept=".json" ref={fileInputRef} onChange={handleImportFile} style={{ display: 'none' }} />
                  <button className="btn btn-ghost" onClick={() => fileInputRef.current?.click()} disabled={importing}>
                    <Upload size={14} /> {importing ? 'Importing...' : 'Import JSON'}
                  </button>
                </div>
              </div>

              {importResult && (
                <div style={{
                  marginTop: 16, padding: '12px 16px', borderRadius: 8, fontSize: '0.85rem',
                  background: importResult.success ? '#052e16' : '#450a0a',
                  border: `1px solid ${importResult.success ? '#166534' : '#991b1b'}`,
                  color: importResult.success ? '#4ade80' : '#fca5a5',
                }}>
                  {importResult.success ? (
                    <>
                      <strong>Import completed successfully.</strong>
                      {importResult.results && (
                        <div style={{ marginTop: 8 }}>
                          {Object.entries(importResult.results).map(([type, r]) => (
                            <div key={type}>{type}: {r.created} created{r.skipped ? `, ${r.skipped} skipped` : ''}{r.errors ? `, ${r.errors} errors` : ''}</div>
                          ))}
                        </div>
                      )}
                    </>
                  ) : (
                    <><strong>Error:</strong> {importResult.error}</>
                  )}
                </div>
              )}
            </div>
          </>
        );

      case 'danger':
        return (
          <>
            <h2 style={{ color: '#ef4444' }}>Danger Zone</h2>
            <div className="section-desc">Irreversible actions — proceed with caution</div>

            <div style={{ padding: 20, background: '#1a1b23', borderRadius: 10, border: '1px solid #7f1d1d' }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 16 }}>
                <div>
                  <div style={{ fontWeight: 600, fontSize: '0.95rem' }}>Wipe All Data</div>
                  <div className="text-sm text-muted" style={{ marginTop: 4 }}>
                    Permanently delete all your links, tags, apps, notifications, settings, and sync data. This cannot be undone.
                  </div>
                </div>
                {!wipeConfirm ? (
                  <button className="btn btn-danger" onClick={() => setWipeConfirm(true)} style={{ flexShrink: 0 }}>
                    <Trash2 size={14} /> Wipe All Data
                  </button>
                ) : (
                  <div style={{ display: 'flex', gap: 8, alignItems: 'center', flexShrink: 0 }}>
                    <span style={{ color: '#fca5a5', fontSize: '0.85rem' }}>Are you sure?</span>
                    <button className="btn btn-danger" onClick={handleWipeAllData} disabled={wiping} style={{ background: '#dc2626' }}>
                      {wiping ? 'Wiping...' : 'Yes, Wipe Everything'}
                    </button>
                    <button className="btn btn-ghost btn-sm" onClick={() => setWipeConfirm(false)}>Cancel</button>
                  </div>
                )}
              </div>

              {wipeResult && (
                <div style={{
                  marginTop: 16, padding: '12px 16px', borderRadius: 8, fontSize: '0.85rem',
                  background: wipeResult.success ? '#052e16' : '#450a0a',
                  border: `1px solid ${wipeResult.success ? '#166534' : '#991b1b'}`,
                  color: wipeResult.success ? '#4ade80' : '#fca5a5',
                }}>
                  {wipeResult.success ? (
                    <>
                      <strong>All data wiped successfully.</strong>
                      {Object.keys(wipeResult.deleted).length > 0 && (
                        <div style={{ marginTop: 8 }}>
                          Deleted: {Object.entries(wipeResult.deleted).map(([k, v]) => `${v} ${k}`).join(', ')}
                        </div>
                      )}
                    </>
                  ) : (
                    <><strong>Error:</strong> {wipeResult.error}</>
                  )}
                </div>
              )}
            </div>
          </>
        );

      default:
        return null;
    }
  };

  return (
    <>
      <div className="page-header" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
        <div><h1><Settings size={24} /> Settings</h1><p>Manage application configuration and data</p></div>
        <button className="btn btn-ghost" onClick={fetchSettings}><RefreshCw size={16} /> Refresh</button>
      </div>

      <div className="settings-layout">
        {/* Sidebar */}
        <div className="settings-sidebar">
          {Object.entries(groups).map(([group, items]) => (
            <div key={group} className="settings-sidebar-section">
              <div className="settings-sidebar-section-title">{group}</div>
              {items.map(({ id, label, icon: Icon }) => (
                <button key={id}
                  className={`settings-sidebar-link${activeSection === id ? ' active' : ''}`}
                  onClick={() => setActiveSection(id)}
                >
                  <Icon /> {label}
                </button>
              ))}
            </div>
          ))}
        </div>

        {/* Content */}
        <div className="settings-content">
          {renderContent()}
        </div>
      </div>
    </>
  );
}
