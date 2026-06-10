import { useState, useEffect } from 'react';
import { componentTypesAPI } from '../api/client';
import { Plus, Pencil, Trash2, X, ToggleLeft, ToggleRight } from 'lucide-react';

const CATEGORIES = ['DataSource', 'Action', 'Logic', 'Custom'];

function ComponentTypeModal({ type, onClose, onSave }) {
  const isEdit = !!type?.id;
  const [form, setForm] = useState({
    name: type?.name || '',
    category: type?.category || 'Action',
    display_name: type?.display_name || '',
    description: type?.description || '',
    icon: type?.icon || '',
    config_schema: type?.config_schema || '',
    executor_class: type?.executor_class || '',
    is_enabled: type?.is_enabled ?? true,
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault();
    setSaving(true);
    setError('');
    try {
      if (isEdit) await componentTypesAPI.update(type.id, form);
      else await componentTypesAPI.create(form);
      onSave();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to save');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" style={{ maxWidth: 600 }} onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit Component Type' : 'Add Component Type'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <div className="form-group">
              <label className="form-label">Name (unique key)</label>
              <input className="form-input" value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} required disabled={isEdit} />
            </div>
            <div className="form-group">
              <label className="form-label">Display Name</label>
              <input className="form-input" value={form.display_name} onChange={e => setForm({ ...form, display_name: e.target.value })} required />
            </div>
            <div className="form-group">
              <label className="form-label">Category</label>
              <select className="form-input" value={form.category} onChange={e => setForm({ ...form, category: e.target.value })}>
                {CATEGORIES.map(c => <option key={c} value={c}>{c}</option>)}
              </select>
            </div>
            <div className="form-group">
              <label className="form-label">Icon (emoji or name)</label>
              <input className="form-input" value={form.icon} onChange={e => setForm({ ...form, icon: e.target.value })} placeholder="⚙️" />
            </div>
          </div>
          <div className="form-group">
            <label className="form-label">Description</label>
            <textarea className="form-input" rows={2} value={form.description} onChange={e => setForm({ ...form, description: e.target.value })} />
          </div>
          <div className="form-group">
            <label className="form-label">Executor Class (C# class name, desktop only)</label>
            <input className="form-input" value={form.executor_class} onChange={e => setForm({ ...form, executor_class: e.target.value })} placeholder="WinWork.Core.Components.MyComponent" />
          </div>
          <div className="form-group">
            <label className="form-label">Config Schema (JSON)</label>
            <textarea className="form-input" rows={5} value={form.config_schema}
              onChange={e => setForm({ ...form, config_schema: e.target.value })}
              style={{ fontFamily: 'monospace', fontSize: 12 }} placeholder='{"inputs": [], "outputs": []}' />
          </div>
          <div className="form-group">
            <label className="form-checkbox">
              <input type="checkbox" checked={form.is_enabled} onChange={e => setForm({ ...form, is_enabled: e.target.checked })} /> Enabled
            </label>
          </div>
          <div className="modal-actions">
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="submit" className="btn btn-primary" disabled={saving}>{saving ? 'Saving…' : 'Save'}</button>
          </div>
        </form>
      </div>
    </div>
  );
}

const CATEGORY_COLORS = { DataSource: 'blue', Action: 'green', Logic: 'yellow', Custom: 'purple' };

export default function ComponentTypesPage() {
  const [types, setTypes] = useState([]);
  const [loading, setLoading] = useState(true);
  const [modal, setModal] = useState(null);
  const [filterCategory, setFilterCategory] = useState('');

  const fetchTypes = () => {
    setLoading(true);
    const params = filterCategory ? { category: filterCategory } : {};
    componentTypesAPI.list(params)
      .then(r => setTypes(r.data.component_types || r.data || []))
      .catch(console.error)
      .finally(() => setLoading(false));
  };

  useEffect(fetchTypes, [filterCategory]);

  const handleDelete = async (id) => {
    if (!confirm('Delete this component type? This may break apps that use it.')) return;
    try { await componentTypesAPI.delete(id); fetchTypes(); } catch { alert('Delete failed'); }
  };

  const handleToggle = async (type) => {
    try {
      await componentTypesAPI.update(type.id, { ...type, is_enabled: !type.is_enabled });
      fetchTypes();
    } catch { alert('Update failed'); }
  };

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>Component Types</h1><p>Reusable step definitions for app workflows</p></div>
        <button className="btn btn-primary" onClick={() => setModal({})}><Plus size={16} /> Add Type</button>
      </div>

      <div className="card" style={{ marginBottom: 16, padding: '12px 16px', display: 'flex', gap: 12, alignItems: 'center' }}>
        <span className="text-sm text-muted">Filter:</span>
        {['', ...CATEGORIES].map(c => (
          <button key={c} className={`btn btn-sm ${filterCategory === c ? 'btn-primary' : 'btn-ghost'}`}
            onClick={() => setFilterCategory(c)}>{c || 'All'}</button>
        ))}
      </div>

      <div className="card">
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Icon</th><th>Display Name</th><th>Name</th><th>Category</th>
                  <th>Built-in</th><th>Enabled</th><th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {types.map(t => (
                  <tr key={t.id}>
                    <td style={{ fontSize: 20 }}>{t.icon || '⚙️'}</td>
                    <td style={{ fontWeight: 500 }}>{t.display_name || t.name}</td>
                    <td className="text-sm text-muted" style={{ fontFamily: 'monospace' }}>{t.name}</td>
                    <td><span className={`badge ${CATEGORY_COLORS[t.category] || 'gray'}`}>{t.category}</span></td>
                    <td>{t.is_built_in ? <span className="badge blue">Built-in</span> : <span className="badge gray">Custom</span>}</td>
                    <td>
                      <button className="btn btn-ghost btn-sm" onClick={() => handleToggle(t)}>
                        {t.is_enabled ? <ToggleRight size={18} style={{ color: '#22c55e' }} /> : <ToggleLeft size={18} style={{ color: '#71717a' }} />}
                      </button>
                    </td>
                    <td>
                      <div className="flex gap-2">
                        <button className="btn btn-ghost btn-sm" onClick={() => setModal(t)}><Pencil size={14} /></button>
                        {!t.is_built_in && (
                          <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => handleDelete(t.id)}><Trash2 size={14} /></button>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
                {types.length === 0 && (
                  <tr><td colSpan={7} style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No component types</td></tr>
                )}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {modal !== null && (
        <ComponentTypeModal
          type={modal?.id ? modal : undefined}
          onClose={() => setModal(null)}
          onSave={() => { setModal(null); fetchTypes(); }}
        />
      )}
    </>
  );
}
