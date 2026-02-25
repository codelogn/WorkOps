import { useState, useEffect } from 'react';
import { appsAPI } from '../api/client';
import { Plus, Pencil, Trash2, Play, X } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

function AppModal({ app, onClose, onSave }) {
  const isEdit = !!app?.id;
  const [form, setForm] = useState({
    name: app?.name || '', description: app?.description || '',
    icon: app?.icon || '', category: app?.category || '',
    is_active: app?.is_active ?? true,
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault(); setSaving(true); setError('');
    try {
      if (isEdit) await appsAPI.update(app.id, form);
      else await appsAPI.create(form);
      onSave();
    } catch (err) { setError(err.response?.data?.error || 'Failed to save'); } finally { setSaving(false); }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit App' : 'Add App'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div className="form-group">
            <label className="form-label">Name</label>
            <input className="form-input" value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} required />
          </div>
          <div className="form-group">
            <label className="form-label">Description</label>
            <textarea className="form-input" rows={3} value={form.description} onChange={e => setForm({ ...form, description: e.target.value })} />
          </div>
          <div className="form-group">
            <label className="form-label">Icon</label>
            <input className="form-input" value={form.icon} onChange={e => setForm({ ...form, icon: e.target.value })} placeholder="Icon name or URL" />
          </div>
          <div className="form-group">
            <label className="form-label">Category</label>
            <input className="form-input" value={form.category} onChange={e => setForm({ ...form, category: e.target.value })} />
          </div>
          <div className="form-group">
            <label className="form-checkbox"><input type="checkbox" checked={form.is_active}
              onChange={e => setForm({ ...form, is_active: e.target.checked })} /> Active</label>
          </div>
          <div className="modal-actions">
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="submit" className="btn btn-primary" disabled={saving}>{saving ? 'Saving...' : 'Save'}</button>
          </div>
        </form>
      </div>
    </div>
  );
}

export default function AppsPage() {
  const [apps, setApps] = useState([]);
  const [loading, setLoading] = useState(true);
  const [modal, setModal] = useState(null);

  const fetchApps = () => {
    setLoading(true);
    appsAPI.list().then(r => {
      const data = r.data;
      setApps(Array.isArray(data) ? data : data.apps || []);
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetchApps, []);

  const handleDelete = async (id) => {
    if (!confirm('Delete this app?')) return;
    try { await appsAPI.delete(id); fetchApps(); } catch { alert('Delete failed'); }
  };

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>Apps</h1><p>{apps.length} apps</p></div>
        <button className="btn btn-primary" onClick={() => setModal('new')}><Plus size={16} /> Add App</button>
      </div>

      <AppDataBanner />

      <div className="card">
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          <div className="table-wrap">
            <table>
              <thead><tr><th>Name</th><th>Category</th><th>Status</th><th>Description</th><th>Actions</th></tr></thead>
              <tbody>
                {apps.map(app => (
                  <tr key={app.id}>
                    <td style={{ fontWeight: 500 }}>{app.icon && <span style={{ marginRight: 8 }}>{app.icon}</span>}{app.name}</td>
                    <td>{app.category || '—'}</td>
                    <td><span className={`badge ${app.is_active !== false ? 'green' : 'gray'}`}>{app.is_active !== false ? 'Active' : 'Inactive'}</span></td>
                    <td className="text-sm text-muted" style={{ maxWidth: 300, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{app.description || '—'}</td>
                    <td>
                      <div className="flex gap-2">
                        <button className="btn btn-ghost btn-sm" onClick={() => setModal(app)}><Pencil size={14} /></button>
                        <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => handleDelete(app.id)}><Trash2 size={14} /></button>
                      </div>
                    </td>
                  </tr>
                ))}
                {apps.length === 0 && <tr><td colSpan={5} style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No apps yet</td></tr>}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {modal && <AppModal app={modal === 'new' ? {} : modal} onClose={() => setModal(null)} onSave={() => { setModal(null); fetchApps(); }} />}
    </>
  );
}
