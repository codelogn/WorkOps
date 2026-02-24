import { useState, useEffect, useCallback } from 'react';
import { linksAPI } from '../api/client';
import { Plus, Pencil, Trash2, ExternalLink, Search, X } from 'lucide-react';

function LinkModal({ link, onClose, onSave }) {
  const isEdit = !!link?.id;
  const [form, setForm] = useState({
    title: link?.title || '', url: link?.url || '', description: link?.description || '',
    link_type: link?.link_type || 'url', parent_id: link?.parent_id || '',
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault(); setSaving(true); setError('');
    try {
      const payload = { ...form };
      if (!payload.parent_id) delete payload.parent_id;
      if (isEdit) await linksAPI.update(link.id, payload);
      else await linksAPI.create(payload);
      onSave();
    } catch (err) { setError(err.response?.data?.error || 'Failed to save'); } finally { setSaving(false); }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit Link' : 'Add Link'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div className="form-group">
            <label className="form-label">Title</label>
            <input className="form-input" value={form.title} onChange={e => setForm({ ...form, title: e.target.value })} required />
          </div>
          <div className="form-group">
            <label className="form-label">URL</label>
            <input className="form-input" value={form.url} onChange={e => setForm({ ...form, url: e.target.value })} placeholder="https://..." />
          </div>
          <div className="form-group">
            <label className="form-label">Description</label>
            <textarea className="form-input" rows={3} value={form.description} onChange={e => setForm({ ...form, description: e.target.value })} />
          </div>
          <div className="form-group">
            <label className="form-label">Type</label>
            <select className="form-select" value={form.link_type} onChange={e => setForm({ ...form, link_type: e.target.value })}>
              <option value="url">URL</option>
              <option value="folder">Folder</option>
              <option value="file">File</option>
              <option value="terminal">Terminal</option>
            </select>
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

export default function LinksPage() {
  const [links, setLinks] = useState([]);
  const [loading, setLoading] = useState(true);
  const [search, setSearch] = useState('');
  const [modal, setModal] = useState(null);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const perPage = 30;

  const fetchLinks = useCallback(() => {
    setLoading(true);
    const fn = search ? linksAPI.search(search) : linksAPI.list({ page, per_page: perPage });
    fn.then(r => {
      const data = r.data;
      setLinks(data.links || data.results || (Array.isArray(data) ? data : []));
      setTotal(data.total || 0);
    }).catch(console.error).finally(() => setLoading(false));
  }, [page, search]);

  useEffect(() => { fetchLinks(); }, [fetchLinks]);

  const handleDelete = async (id) => {
    if (!confirm('Delete this link?')) return;
    try { await linksAPI.delete(id); fetchLinks(); } catch (err) { alert('Delete failed'); }
  };

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>Links</h1><p>{total} total links</p></div>
        <button className="btn btn-primary" onClick={() => setModal('new')}><Plus size={16} /> Add Link</button>
      </div>

      <div className="card mb-4">
        <div className="flex gap-2 items-center">
          <Search size={16} style={{ color: '#71717a' }} />
          <input className="form-input" style={{ flex: 1 }} placeholder="Search links..."
            value={search} onChange={e => { setSearch(e.target.value); setPage(1); }} />
          {search && <button className="btn btn-ghost btn-sm" onClick={() => setSearch('')}><X size={14} /></button>}
        </div>
      </div>

      <div className="card">
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          <>
            <div className="data-list">
              {links.map(link => (
                <div key={link.id} className="data-item">
                  <div className="data-item-icon">{link.link_type === 'folder' ? '📁' : '🔗'}</div>
                  <div className="data-item-content">
                    <div className="data-item-title">{link.title || link.url || 'Untitled'}</div>
                    <div className="data-item-meta">
                      {link.url && <a href={link.url} target="_blank" rel="noopener noreferrer">{link.url}</a>}
                      {link.description && <span> — {link.description}</span>}
                    </div>
                  </div>
                  {link.tags?.length > 0 && (
                    <div className="flex gap-2" style={{ flexShrink: 0 }}>
                      {link.tags.slice(0, 3).map(t => <span key={t.id || t} className="badge blue">{t.name || t}</span>)}
                    </div>
                  )}
                  <div className="data-item-actions">
                    {link.url && <a href={link.url} target="_blank" rel="noopener noreferrer" className="btn btn-ghost btn-sm"><ExternalLink size={14} /></a>}
                    <button className="btn btn-ghost btn-sm" onClick={() => setModal(link)}><Pencil size={14} /></button>
                    <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => handleDelete(link.id)}><Trash2 size={14} /></button>
                  </div>
                </div>
              ))}
              {links.length === 0 && <p style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No links found</p>}
            </div>
            {!search && total > perPage && (
              <div className="pagination">
                <button disabled={page <= 1} onClick={() => setPage(p => p - 1)}>Previous</button>
                <span>Page {page} of {Math.ceil(total / perPage)}</span>
                <button disabled={page >= Math.ceil(total / perPage)} onClick={() => setPage(p => p + 1)}>Next</button>
              </div>
            )}
          </>
        )}
      </div>

      {modal && <LinkModal link={modal === 'new' ? {} : modal} onClose={() => setModal(null)} onSave={() => { setModal(null); fetchLinks(); }} />}
    </>
  );
}
