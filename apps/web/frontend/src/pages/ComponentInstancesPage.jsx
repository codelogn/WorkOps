import { useState, useEffect } from 'react';
import { componentInstancesAPI, componentTypesAPI } from '../api/client';
import { Plus, Pencil, Trash2, X, History, RotateCcw } from 'lucide-react';

function InstanceModal({ instance, types, onClose, onSave }) {
  const isEdit = !!instance?.id;
  const [form, setForm] = useState({
    name: instance?.name || '',
    description: instance?.description || '',
    component_type_id: instance?.component_type_id || (types[0]?.id ?? ''),
    configuration: instance?.configuration || '',
    icon: instance?.icon || '',
    color: instance?.color || '#007ACC',
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault();
    setSaving(true);
    setError('');
    try {
      if (isEdit) await componentInstancesAPI.update(instance.id, form);
      else await componentInstancesAPI.create(form);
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
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit Instance' : 'Add Instance'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <div className="form-group">
              <label className="form-label">Name</label>
              <input className="form-input" value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} required />
            </div>
            <div className="form-group">
              <label className="form-label">Component Type</label>
              <select className="form-input" value={form.component_type_id}
                onChange={e => setForm({ ...form, component_type_id: parseInt(e.target.value) })} disabled={isEdit}>
                {types.map(t => <option key={t.id} value={t.id}>{t.display_name || t.name}</option>)}
              </select>
            </div>
            <div className="form-group">
              <label className="form-label">Icon (emoji)</label>
              <input className="form-input" value={form.icon} onChange={e => setForm({ ...form, icon: e.target.value })} placeholder="⚙️" />
            </div>
            <div className="form-group">
              <label className="form-label">Color</label>
              <div className="flex gap-2 items-center">
                <input type="color" value={form.color} onChange={e => setForm({ ...form, color: e.target.value })} style={{ width: 40, height: 36, padding: 2 }} />
                <input className="form-input" value={form.color} onChange={e => setForm({ ...form, color: e.target.value })} style={{ flex: 1 }} />
              </div>
            </div>
          </div>
          <div className="form-group">
            <label className="form-label">Description</label>
            <textarea className="form-input" rows={2} value={form.description} onChange={e => setForm({ ...form, description: e.target.value })} />
          </div>
          <div className="form-group">
            <label className="form-label">Configuration (JSON)</label>
            <textarea className="form-input" rows={6} value={form.configuration}
              onChange={e => setForm({ ...form, configuration: e.target.value })}
              style={{ fontFamily: 'monospace', fontSize: 12 }} placeholder="{}" />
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

function VersionHistoryModal({ instance, onClose }) {
  const [versions, setVersions] = useState([]);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    componentInstancesAPI.versions(instance.id)
      .then(r => setVersions(r.data.versions || []))
      .catch(console.error)
      .finally(() => setLoading(false));
  }, [instance.id]);

  const handleRollback = async (ver) => {
    if (!confirm(`Rollback to version ${ver.version_number}?`)) return;
    try {
      await componentInstancesAPI.rollback(instance.id, ver.id);
      alert('Rolled back successfully');
      onClose();
    } catch { alert('Rollback failed'); }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" style={{ maxWidth: 700 }} onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>Version History — {instance.name}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          <div className="table-wrap">
            <table>
              <thead><tr><th>Version</th><th>Date</th><th>Notes</th><th>Configuration</th><th></th></tr></thead>
              <tbody>
                {versions.map(ver => (
                  <tr key={ver.id}>
                    <td><span className="badge blue">v{ver.version_number}</span></td>
                    <td className="text-sm">{new Date(ver.created_at).toLocaleString()}</td>
                    <td className="text-sm text-muted">{ver.change_notes || '—'}</td>
                    <td className="text-sm text-muted" style={{ maxWidth: 200, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', fontFamily: 'monospace' }}>
                      {ver.configuration}
                    </td>
                    <td>
                      <button className="btn btn-ghost btn-sm" title="Rollback to this version" onClick={() => handleRollback(ver)}>
                        <RotateCcw size={14} />
                      </button>
                    </td>
                  </tr>
                ))}
                {versions.length === 0 && <tr><td colSpan={5} style={{ textAlign: 'center', color: '#71717a', padding: 20 }}>No versions yet</td></tr>}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}

export default function ComponentInstancesPage() {
  const [instances, setInstances] = useState([]);
  const [types, setTypes] = useState([]);
  const [loading, setLoading] = useState(true);
  const [modal, setModal] = useState(null);
  const [historyModal, setHistoryModal] = useState(null);

  const fetchData = () => {
    setLoading(true);
    Promise.all([componentInstancesAPI.list(), componentTypesAPI.list()])
      .then(([instR, typesR]) => {
        setInstances(instR.data.component_instances || instR.data || []);
        setTypes(typesR.data.component_types || typesR.data || []);
      })
      .catch(console.error)
      .finally(() => setLoading(false));
  };

  useEffect(fetchData, []);

  const handleDelete = async (id) => {
    if (!confirm('Delete this component instance? Any steps using it will lose the shared config.')) return;
    try { await componentInstancesAPI.delete(id); fetchData(); } catch { alert('Delete failed'); }
  };

  const getTypeName = (typeId) => types.find(t => t.id === typeId)?.display_name || `Type #${typeId}`;

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>Component Instances</h1><p>Shared reusable step configurations</p></div>
        <button className="btn btn-primary" onClick={() => setModal({})} disabled={types.length === 0}>
          <Plus size={16} /> Add Instance
        </button>
      </div>

      <div className="card">
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr><th>Icon</th><th>Name</th><th>Component Type</th><th>Version</th><th>Description</th><th>Actions</th></tr>
              </thead>
              <tbody>
                {instances.map(inst => (
                  <tr key={inst.id}>
                    <td>
                      <span style={{
                        display: 'inline-flex', alignItems: 'center', justifyContent: 'center',
                        width: 28, height: 28, borderRadius: '50%',
                        background: inst.color || '#007ACC', fontSize: 14,
                      }}>{inst.icon || '⚙️'}</span>
                    </td>
                    <td style={{ fontWeight: 500 }}>{inst.name}</td>
                    <td><span className="badge gray">{getTypeName(inst.component_type_id)}</span></td>
                    <td><span className="badge blue">v{inst.version}</span></td>
                    <td className="text-sm text-muted" style={{ maxWidth: 250, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                      {inst.description || '—'}
                    </td>
                    <td>
                      <div className="flex gap-2">
                        <button className="btn btn-ghost btn-sm" title="Version history" onClick={() => setHistoryModal(inst)}>
                          <History size={14} />
                        </button>
                        <button className="btn btn-ghost btn-sm" onClick={() => setModal(inst)}><Pencil size={14} /></button>
                        <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => handleDelete(inst.id)}><Trash2 size={14} /></button>
                      </div>
                    </td>
                  </tr>
                ))}
                {instances.length === 0 && (
                  <tr><td colSpan={6} style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No component instances</td></tr>
                )}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {modal !== null && (
        <InstanceModal
          instance={modal?.id ? modal : undefined}
          types={types}
          onClose={() => setModal(null)}
          onSave={() => { setModal(null); fetchData(); }}
        />
      )}
      {historyModal && (
        <VersionHistoryModal instance={historyModal} onClose={() => setHistoryModal(null)} />
      )}
    </>
  );
}
