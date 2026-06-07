import { useState, useEffect } from 'react';
import { hotnavsAPI } from '../api/client';
import { Plus, Pencil, Trash2, X, Navigation, FolderOpen, FileText } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

function HotNavModal({ hotnav, onClose, onSave }) {
  const isEdit = !!hotnav?.id;
  const [form, setForm] = useState({
    name: hotnav?.name || '',
    include_files: hotnav?.include_files ?? false,
    max_depth: hotnav?.max_depth ?? 3,
    sort_order: hotnav?.sort_order || 0,
  });
  const [roots, setRoots] = useState(
    (hotnav?.roots && hotnav.roots.length > 0)
      ? hotnav.roots.map(r => r.path)
      : ['']
  );
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const addRoot = () => setRoots(r => [...r, '']);
  const removeRoot = (i) => setRoots(r => r.filter((_, idx) => idx !== i));
  const updateRoot = (i, val) => setRoots(r => r.map((p, idx) => idx === i ? val : p));

  const handleSubmit = async (e) => {
    e.preventDefault(); setSaving(true); setError('');
    try {
      const payload = {
        ...form,
        roots: roots.filter(p => p.trim()).map((path, i) => ({ path: path.trim(), sort_order: i })),
      };
      if (isEdit) await hotnavsAPI.update(hotnav.id, payload);
      else await hotnavsAPI.create(payload);
      onSave();
    } catch (err) { setError(err.response?.data?.error || 'Failed to save'); } finally { setSaving(false); }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()} style={{ maxWidth: 480 }}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit HotNav' : 'Add HotNav'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div className="form-group">
            <label className="form-label">Name</label>
            <input className="form-input" value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} required />
          </div>

          {/* Root Paths */}
          <div className="form-group">
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 6 }}>
              <label className="form-label" style={{ margin: 0 }}>Root Paths</label>
              <button type="button" className="btn btn-ghost btn-sm" onClick={addRoot} style={{ fontSize: 12 }}>
                <Plus size={12} /> Add Path
              </button>
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
              {roots.map((path, i) => (
                <div key={i} style={{ display: 'flex', gap: 6 }}>
                  <div style={{ position: 'relative', flex: 1, display: 'flex', alignItems: 'center' }}>
                    <FolderOpen size={13} style={{ position: 'absolute', left: 8, color: '#71717a', pointerEvents: 'none' }} />
                    <input
                      className="form-input"
                      value={path}
                      onChange={e => updateRoot(i, e.target.value)}
                      placeholder="e.g. C:\Projects or /home/user"
                      style={{ paddingLeft: 28 }}
                    />
                  </div>
                  {roots.length > 1 && (
                    <button type="button" className="btn btn-ghost btn-sm" onClick={() => removeRoot(i)} style={{ color: '#ef4444', flexShrink: 0 }}>
                      <X size={14} />
                    </button>
                  )}
                </div>
              ))}
            </div>
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <div className="form-group">
              <label className="form-label">Max Depth</label>
              <input className="form-input" type="number" min="1" max="10" value={form.max_depth} onChange={e => setForm({ ...form, max_depth: parseInt(e.target.value) || 3 })} />
            </div>
            <div className="form-group">
              <label className="form-label">Sort Order</label>
              <input className="form-input" type="number" value={form.sort_order} onChange={e => setForm({ ...form, sort_order: parseInt(e.target.value) || 0 })} />
            </div>
          </div>
          <div className="form-group" style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <input type="checkbox" id="include-files" checked={form.include_files} onChange={e => setForm({ ...form, include_files: e.target.checked })} />
            <label htmlFor="include-files" className="form-label" style={{ margin: 0 }}>Include Files</label>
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

export default function HotNavsPage() {
  const [hotnavs, setHotnavs] = useState([]);
  const [loading, setLoading] = useState(true);
  const [modal, setModal] = useState(null);

  const fetchHotNavs = () => {
    setLoading(true);
    hotnavsAPI.list().then(r => {
      const data = r.data;
      setHotnavs(Array.isArray(data) ? data : data.hotnavs || []);
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetchHotNavs, []);

  const handleDelete = async (id) => {
    if (!confirm('Delete this HotNav?')) return;
    try { await hotnavsAPI.delete(id); fetchHotNavs(); } catch { alert('Delete failed'); }
  };

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>HotNavs</h1><p>Quick navigation shortcuts</p></div>
        <button className="btn btn-primary" onClick={() => setModal('new')}><Plus size={16} /> Add HotNav</button>
      </div>

      <AppDataBanner />

      <div className="card">
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          <div className="data-list">
            {hotnavs.map(hn => (
              <div key={hn.id} className="data-item" style={{ alignItems: 'flex-start' }}>
                <div className="data-item-icon" style={{ marginTop: 2 }}><Navigation size={18} /></div>
                <div className="data-item-content">
                  <div className="data-item-title">{hn.name}</div>
                  {hn.roots && hn.roots.length > 0 ? (
                    <div style={{ display: 'flex', flexDirection: 'column', gap: 2, marginTop: 4 }}>
                      {hn.roots.map((r, i) => (
                        <div key={r.id || i} className="data-item-meta" style={{ display: 'flex', alignItems: 'center', gap: 4 }}>
                          <FolderOpen size={12} style={{ flexShrink: 0, color: '#a1a1aa' }} />
                          <span style={{ wordBreak: 'break-all' }}>{r.path}</span>
                        </div>
                      ))}
                    </div>
                  ) : (
                    <div className="data-item-meta">No root paths</div>
                  )}
                </div>
                <div style={{ display: 'flex', gap: 6, flexShrink: 0 }}>
                  {hn.include_files && <span className="badge blue" title="Include files"><FileText size={11} style={{ marginRight: 3 }} />Files</span>}
                  <span className="badge gray">Depth: {hn.max_depth ?? '∞'}</span>
                  <span className="badge gray">#{hn.sort_order || 0}</span>
                </div>
                <div className="data-item-actions">
                  <button className="btn btn-ghost btn-sm" onClick={() => setModal(hn)}><Pencil size={14} /></button>
                  <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => handleDelete(hn.id)}><Trash2 size={14} /></button>
                </div>
              </div>
            ))}
            {hotnavs.length === 0 && <p style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No HotNavs yet</p>}
          </div>
        )}
      </div>

      {modal && <HotNavModal hotnav={modal === 'new' ? {} : modal} onClose={() => setModal(null)} onSave={() => { setModal(null); fetchHotNavs(); }} />}
    </>
  );
}
