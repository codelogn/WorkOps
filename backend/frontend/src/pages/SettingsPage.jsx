import { useState, useEffect } from 'react';
import { settingsAPI } from '../api/client';
import { Save, RefreshCw } from 'lucide-react';

export default function SettingsPage() {
  const [settings, setSettings] = useState([]);
  const [loading, setLoading] = useState(true);
  const [editValues, setEditValues] = useState({});
  const [saving, setSaving] = useState({});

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

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>Settings</h1><p>Application settings</p></div>
        <button className="btn btn-ghost" onClick={fetchSettings}><RefreshCw size={16} /> Refresh</button>
      </div>

      <div className="card">
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          settings.length === 0 ? (
            <p style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No settings found</p>
          ) : (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
              {settings.map(s => (
                <div key={s.key} style={{ display: 'flex', alignItems: 'center', gap: 12, padding: '12px 0', borderBottom: '1px solid #1e1f2a' }}>
                  <div style={{ minWidth: 200 }}>
                    <div style={{ fontWeight: 500 }}>{s.key}</div>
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
      </div>
    </>
  );
}
