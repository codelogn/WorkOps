import { useState, useEffect } from 'react';
import { tagsAPI } from '../api/client';
import { Plus, Pencil, Trash2, X } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

function TagModal({ tag, onClose, onSave }) {
  const isEdit = !!tag?.id;
  const [form, setForm] = useState({ name: tag?.name || '', color: tag?.color || '#3b82f6' });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault(); setSaving(true); setError('');
    try {
      if (isEdit) await tagsAPI.update(tag.id, form);
      else await tagsAPI.create(form);
      onSave();
    } catch (err) { setError(err.response?.data?.error || 'Failed to save'); } finally { setSaving(false); }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()} style={{ maxWidth: 400 }}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit Tag' : 'Add Tag'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div className="form-group">
            <label className="form-label">Name</label>
            <input className="form-input" value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} required />
          </div>
          <div className="form-group">
            <label className="form-label">Color</label>
            <div className="flex gap-2 items-center">
              <input type="color" value={form.color} onChange={e => setForm({ ...form, color: e.target.value })} style={{ width: 40, height: 36, border: 'none', background: 'none', cursor: 'pointer' }} />
              <input className="form-input" value={form.color} onChange={e => setForm({ ...form, color: e.target.value })} style={{ flex: 1 }} />
            </div>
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

export default function TagsPage() {
  const [tags, setTags] = useState([]);
  const [loading, setLoading] = useState(true);
  const [modal, setModal] = useState(null);

  const fetchTags = () => {
    setLoading(true);
    tagsAPI.list().then(r => {
      const data = r.data;
      setTags(Array.isArray(data) ? data : data.tags || []);
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetchTags, []);

  const handleDelete = async (id) => {
    if (!confirm('Delete this tag?')) return;
    try { await tagsAPI.delete(id); fetchTags(); } catch { alert('Delete failed'); }
  };

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>Tags</h1><p>{tags.length} tags</p></div>
        <button className="btn btn-primary" onClick={() => setModal('new')}><Plus size={16} /> Add Tag</button>
      </div>

      <AppDataBanner />

      <div className="card">
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: 12 }}>
            {tags.map(tag => (
              <div key={tag.id} style={{
                display: 'flex', alignItems: 'center', gap: 10, padding: '10px 16px',
                background: '#1a1b23', borderRadius: 8, border: '1px solid #27272a',
                borderLeft: `3px solid ${tag.color || '#3b82f6'}`,
              }}>
                <span style={{ fontWeight: 500 }}>{tag.name}</span>
                {tag.link_count != null && <span className="badge gray">{tag.link_count}</span>}
                <button className="btn btn-ghost btn-sm" onClick={() => setModal(tag)}><Pencil size={12} /></button>
                <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => handleDelete(tag.id)}><Trash2 size={12} /></button>
              </div>
            ))}
            {tags.length === 0 && <p style={{ textAlign: 'center', color: '#71717a', padding: 40, width: '100%' }}>No tags yet</p>}
          </div>
        )}
      </div>

      {modal && <TagModal tag={modal === 'new' ? {} : modal} onClose={() => setModal(null)} onSave={() => { setModal(null); fetchTags(); }} />}
    </>
  );
}
