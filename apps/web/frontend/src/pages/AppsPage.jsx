import { useState, useEffect } from 'react';
import { appsAPI, appStepsAPI, appTriggersAPI, componentTypesAPI } from '../api/client';
import { Plus, Pencil, Trash2, X, Play, RotateCcw, ChevronRight } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

// ── Helpers ──────────────────────────────────────────────────────────────────

const TRIGGER_TYPES = ['cron', 'startup', 'hotkey'];
const STATUS_COLORS = { Success: 'green', Failed: 'red', Running: 'blue' };

function duration(started, completed) {
  if (!started) return '—';
  const end = completed ? new Date(completed) : new Date();
  const ms = end - new Date(started);
  if (ms < 1000) return `${ms}ms`;
  if (ms < 60000) return `${(ms / 1000).toFixed(1)}s`;
  return `${Math.floor(ms / 60000)}m ${Math.floor((ms % 60000) / 1000)}s`;
}

// ── App list / create ─────────────────────────────────────────────────────────

function AppFormModal({ app, onClose, onSave }) {
  const isEdit = !!app?.id;
  const [form, setForm] = useState({
    name: app?.name || '',
    description: app?.description || '',
    icon: app?.icon || '',
    is_active: app?.is_active ?? true,
    show_in_menu: app?.show_in_menu ?? false,
    run_as_service: app?.run_as_service ?? false,
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault();
    setSaving(true);
    setError('');
    try {
      if (isEdit) await appsAPI.update(app.id, form);
      else await appsAPI.create(form);
      onSave();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to save');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit App' : 'New App'}</h2>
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
            <label className="form-label">Icon (emoji)</label>
            <input className="form-input" value={form.icon} onChange={e => setForm({ ...form, icon: e.target.value })} placeholder="🧩" />
          </div>
          <div style={{ display: 'flex', gap: 16, flexWrap: 'wrap' }}>
            <label className="form-checkbox"><input type="checkbox" checked={form.is_active} onChange={e => setForm({ ...form, is_active: e.target.checked })} /> Active</label>
            <label className="form-checkbox"><input type="checkbox" checked={form.show_in_menu} onChange={e => setForm({ ...form, show_in_menu: e.target.checked })} /> Show in Menu</label>
            <label className="form-checkbox"><input type="checkbox" checked={form.run_as_service} onChange={e => setForm({ ...form, run_as_service: e.target.checked })} /> Run as Service</label>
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

// ── Steps & Connections tab ───────────────────────────────────────────────────

function StepModal({ step, appId, types, onClose, onSave }) {
  const isEdit = !!step?.id;
  const [form, setForm] = useState({
    app_id: appId,
    step_name: step?.step_name || '',
    component_type_id: step?.component_type_id || (types[0]?.id ?? ''),
    step_order: step?.step_order ?? 0,
    configuration: step?.configuration || '{}',
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault();
    setSaving(true);
    setError('');
    try {
      if (isEdit) await appStepsAPI.update(step.id, form);
      else await appStepsAPI.create(form);
      onSave();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to save');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" style={{ maxWidth: 560 }} onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit Step' : 'Add Step'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <div className="form-group" style={{ gridColumn: '1/-1' }}>
              <label className="form-label">Step Name</label>
              <input className="form-input" value={form.step_name} onChange={e => setForm({ ...form, step_name: e.target.value })} required />
            </div>
            <div className="form-group">
              <label className="form-label">Component Type</label>
              <select className="form-input" value={form.component_type_id}
                onChange={e => setForm({ ...form, component_type_id: parseInt(e.target.value) })}>
                {types.map(t => <option key={t.id} value={t.id}>{t.display_name || t.name}</option>)}
              </select>
            </div>
            <div className="form-group">
              <label className="form-label">Order</label>
              <input className="form-input" type="number" value={form.step_order}
                onChange={e => setForm({ ...form, step_order: parseInt(e.target.value) })} />
            </div>
          </div>
          <div className="form-group">
            <label className="form-label">Configuration (JSON)</label>
            <textarea className="form-input" rows={5} value={form.configuration}
              onChange={e => setForm({ ...form, configuration: e.target.value })}
              style={{ fontFamily: 'monospace', fontSize: 12 }} />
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

function ConnectionModal({ connection, appId, steps, onClose, onSave }) {
  const isEdit = !!connection?.id;
  const [form, setForm] = useState({
    app_id: appId,
    from_step_id: connection?.from_step_id || steps[0]?.id || '',
    to_step_id: connection?.to_step_id || steps[1]?.id || steps[0]?.id || '',
    connection_condition: connection?.connection_condition || '',
    output_mappings_json: connection?.output_mappings_json || '[]',
    priority: connection?.priority ?? 0,
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault();
    setSaving(true);
    setError('');
    try {
      if (isEdit) {
        // connections don't have PUT; delete + recreate
        await appStepsAPI.deleteConnection(connection.id);
        await appStepsAPI.createConnection(form);
      } else {
        await appStepsAPI.createConnection(form);
      }
      onSave();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to save');
    } finally {
      setSaving(false);
    }
  };

  const stepName = (id) => steps.find(s => s.id === parseInt(id))?.step_name || `#${id}`;

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" style={{ maxWidth: 560 }} onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit Connection' : 'Add Connection'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr auto 1fr', gap: 8, alignItems: 'end' }}>
            <div className="form-group">
              <label className="form-label">From Step</label>
              <select className="form-input" value={form.from_step_id}
                onChange={e => setForm({ ...form, from_step_id: parseInt(e.target.value) })}>
                {steps.map(s => <option key={s.id} value={s.id}>{s.step_name}</option>)}
              </select>
            </div>
            <ChevronRight size={18} style={{ marginBottom: 8, color: '#71717a' }} />
            <div className="form-group">
              <label className="form-label">To Step</label>
              <select className="form-input" value={form.to_step_id}
                onChange={e => setForm({ ...form, to_step_id: parseInt(e.target.value) })}>
                {steps.map(s => <option key={s.id} value={s.id}>{s.step_name}</option>)}
              </select>
            </div>
          </div>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <div className="form-group">
              <label className="form-label">Condition (expression)</label>
              <input className="form-input" value={form.connection_condition}
                onChange={e => setForm({ ...form, connection_condition: e.target.value })}
                placeholder="e.g. @{output.status} == 'ok'" />
            </div>
            <div className="form-group">
              <label className="form-label">Priority</label>
              <input className="form-input" type="number" value={form.priority}
                onChange={e => setForm({ ...form, priority: parseInt(e.target.value) })} />
            </div>
          </div>
          <div className="form-group">
            <label className="form-label">Output Mappings (JSON array)</label>
            <textarea className="form-input" rows={4} value={form.output_mappings_json}
              onChange={e => setForm({ ...form, output_mappings_json: e.target.value })}
              style={{ fontFamily: 'monospace', fontSize: 12 }}
              placeholder='[{"fromOutput":"result","toInput":"data"}]' />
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

function StepsTab({ appId }) {
  const [steps, setSteps] = useState([]);
  const [connections, setConnections] = useState([]);
  const [types, setTypes] = useState([]);
  const [loading, setLoading] = useState(true);
  const [stepModal, setStepModal] = useState(null);
  const [connModal, setConnModal] = useState(null);

  const fetchAll = () => {
    setLoading(true);
    Promise.all([
      appStepsAPI.listForApp(appId),
      appStepsAPI.listConnections(appId),
      componentTypesAPI.list(),
    ]).then(([sR, cR, tR]) => {
      setSteps(sR.data.steps || []);
      setConnections(cR.data.connections || []);
      setTypes(tR.data.component_types || tR.data || []);
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetchAll, [appId]);

  const deleteStep = async (id) => {
    if (!confirm('Delete step?')) return;
    try { await appStepsAPI.delete(id); fetchAll(); } catch { alert('Delete failed'); }
  };

  const deleteConn = async (id) => {
    if (!confirm('Delete connection?')) return;
    try { await appStepsAPI.deleteConnection(id); fetchAll(); } catch { alert('Delete failed'); }
  };

  const stepName = (id) => steps.find(s => s.id === id)?.step_name || `#${id}`;
  const typeName = (id) => types.find(t => t.id === id)?.display_name || `Type #${id}`;

  if (loading) return <div className="loading-page"><div className="spinner" /></div>;

  return (
    <div>
      <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 24 }}>
        {/* Steps */}
        <div>
          <div className="flex justify-between items-center" style={{ marginBottom: 12 }}>
            <h3 style={{ margin: 0 }}>Steps ({steps.length})</h3>
            <button className="btn btn-primary btn-sm" onClick={() => setStepModal({})} disabled={types.length === 0}>
              <Plus size={14} /> Add
            </button>
          </div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>#</th><th>Name</th><th>Type</th><th></th></tr></thead>
              <tbody>
                {steps.map(s => (
                  <tr key={s.id}>
                    <td className="text-sm text-muted">{s.step_order}</td>
                    <td style={{ fontWeight: 500 }}>{s.step_name}</td>
                    <td className="text-sm"><span className="badge gray">{typeName(s.component_type_id)}</span></td>
                    <td>
                      <div className="flex gap-1">
                        <button className="btn btn-ghost btn-sm" onClick={() => setStepModal(s)}><Pencil size={12} /></button>
                        <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => deleteStep(s.id)}><Trash2 size={12} /></button>
                      </div>
                    </td>
                  </tr>
                ))}
                {steps.length === 0 && <tr><td colSpan={4} style={{ textAlign: 'center', color: '#71717a', padding: 20 }}>No steps yet</td></tr>}
              </tbody>
            </table>
          </div>
        </div>

        {/* Connections */}
        <div>
          <div className="flex justify-between items-center" style={{ marginBottom: 12 }}>
            <h3 style={{ margin: 0 }}>Connections ({connections.length})</h3>
            <button className="btn btn-primary btn-sm" onClick={() => setConnModal({})} disabled={steps.length < 2}>
              <Plus size={14} /> Add
            </button>
          </div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>From</th><th></th><th>To</th><th>Condition</th><th></th></tr></thead>
              <tbody>
                {connections.map(c => (
                  <tr key={c.id}>
                    <td className="text-sm">{stepName(c.from_step_id)}</td>
                    <td className="text-muted">→</td>
                    <td className="text-sm">{stepName(c.to_step_id)}</td>
                    <td className="text-sm text-muted" style={{ maxWidth: 120, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                      {c.connection_condition || '—'}
                    </td>
                    <td>
                      <div className="flex gap-1">
                        <button className="btn btn-ghost btn-sm" onClick={() => setConnModal(c)}><Pencil size={12} /></button>
                        <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => deleteConn(c.id)}><Trash2 size={12} /></button>
                      </div>
                    </td>
                  </tr>
                ))}
                {connections.length === 0 && <tr><td colSpan={5} style={{ textAlign: 'center', color: '#71717a', padding: 20 }}>No connections</td></tr>}
              </tbody>
            </table>
          </div>
        </div>
      </div>

      {stepModal !== null && (
        <StepModal step={stepModal?.id ? stepModal : undefined} appId={appId} types={types}
          onClose={() => setStepModal(null)} onSave={() => { setStepModal(null); fetchAll(); }} />
      )}
      {connModal !== null && (
        <ConnectionModal connection={connModal?.id ? connModal : undefined} appId={appId} steps={steps}
          onClose={() => setConnModal(null)} onSave={() => { setConnModal(null); fetchAll(); }} />
      )}
    </div>
  );
}

// ── Triggers tab ──────────────────────────────────────────────────────────────

function TriggerModal({ trigger, appId, onClose, onSave }) {
  const isEdit = !!trigger?.id;
  const [form, setForm] = useState({
    app_id: appId,
    trigger_type: trigger?.trigger_type || 'cron',
    cron_expression: trigger?.cron_expression || '',
    hotkey_combo: trigger?.hotkey_combo || '',
    trigger_config: trigger?.trigger_config || '{}',
    is_enabled: trigger?.is_enabled ?? true,
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault();
    setSaving(true);
    setError('');
    try {
      if (isEdit) await appTriggersAPI.update(trigger.id, form);
      else await appTriggersAPI.create(form);
      onSave();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to save');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit Trigger' : 'Add Trigger'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div className="form-group">
            <label className="form-label">Type</label>
            <select className="form-input" value={form.trigger_type}
              onChange={e => setForm({ ...form, trigger_type: e.target.value })}>
              {TRIGGER_TYPES.map(t => <option key={t} value={t}>{t.charAt(0).toUpperCase() + t.slice(1)}</option>)}
            </select>
          </div>
          {form.trigger_type === 'cron' && (
            <div className="form-group">
              <label className="form-label">Cron Expression</label>
              <input className="form-input" value={form.cron_expression}
                onChange={e => setForm({ ...form, cron_expression: e.target.value })}
                placeholder="0 * * * * (every hour)" />
              <div className="text-sm text-muted" style={{ marginTop: 4 }}>
                Format: minute hour day month weekday
              </div>
            </div>
          )}
          {form.trigger_type === 'hotkey' && (
            <div className="form-group">
              <label className="form-label">Hotkey Combo</label>
              <input className="form-input" value={form.hotkey_combo}
                onChange={e => setForm({ ...form, hotkey_combo: e.target.value })}
                placeholder="Ctrl+Shift+F5" />
            </div>
          )}
          <div className="form-group">
            <label className="form-label">Config (JSON, optional)</label>
            <textarea className="form-input" rows={3} value={form.trigger_config}
              onChange={e => setForm({ ...form, trigger_config: e.target.value })}
              style={{ fontFamily: 'monospace', fontSize: 12 }} />
          </div>
          <div className="form-group">
            <label className="form-checkbox">
              <input type="checkbox" checked={form.is_enabled}
                onChange={e => setForm({ ...form, is_enabled: e.target.checked })} /> Enabled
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

function TriggersTab({ appId }) {
  const [triggers, setTriggers] = useState([]);
  const [loading, setLoading] = useState(true);
  const [modal, setModal] = useState(null);

  const fetchTriggers = () => {
    setLoading(true);
    appTriggersAPI.listForApp(appId)
      .then(r => setTriggers(r.data.triggers || []))
      .catch(console.error)
      .finally(() => setLoading(false));
  };

  useEffect(fetchTriggers, [appId]);

  const deleteTrigger = async (id) => {
    if (!confirm('Delete trigger?')) return;
    try { await appTriggersAPI.delete(id); fetchTriggers(); } catch { alert('Delete failed'); }
  };

  const toggleTrigger = async (t) => {
    try { await appTriggersAPI.toggle(t.id); fetchTriggers(); } catch { alert('Update failed'); }
  };

  if (loading) return <div className="loading-page"><div className="spinner" /></div>;

  return (
    <div>
      <div className="flex justify-between items-center" style={{ marginBottom: 12 }}>
        <h3 style={{ margin: 0 }}>Triggers</h3>
        <button className="btn btn-primary btn-sm" onClick={() => setModal({})}><Plus size={14} /> Add</button>
      </div>
      <div className="table-wrap">
        <table>
          <thead><tr><th>Type</th><th>Configuration</th><th>Enabled</th><th>Actions</th></tr></thead>
          <tbody>
            {triggers.map(t => (
              <tr key={t.id}>
                <td><span className="badge blue">{t.trigger_type}</span></td>
                <td className="text-sm">
                  {t.trigger_type === 'cron' && (t.cron_expression || '—')}
                  {t.trigger_type === 'hotkey' && (t.hotkey_combo || '—')}
                  {t.trigger_type === 'startup' && 'On application start'}
                </td>
                <td>
                  <button className="btn btn-ghost btn-sm" onClick={() => toggleTrigger(t)}>
                    <span className={`badge ${t.is_enabled ? 'green' : 'gray'}`}>{t.is_enabled ? 'Yes' : 'No'}</span>
                  </button>
                </td>
                <td>
                  <div className="flex gap-2">
                    <button className="btn btn-ghost btn-sm" onClick={() => setModal(t)}><Pencil size={14} /></button>
                    <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => deleteTrigger(t.id)}><Trash2 size={14} /></button>
                  </div>
                </td>
              </tr>
            ))}
            {triggers.length === 0 && <tr><td colSpan={4} style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No triggers</td></tr>}
          </tbody>
        </table>
      </div>
      {modal !== null && (
        <TriggerModal trigger={modal?.id ? modal : undefined} appId={appId}
          onClose={() => setModal(null)} onSave={() => { setModal(null); fetchTriggers(); }} />
      )}
    </div>
  );
}

// ── Versions tab ──────────────────────────────────────────────────────────────

function VersionsTab({ appId, app, onRefreshApp }) {
  const [versions, setVersions] = useState([]);
  const [loading, setLoading] = useState(true);
  const [publishing, setPublishing] = useState(false);
  const [releaseNotes, setReleaseNotes] = useState('');
  const [showPublish, setShowPublish] = useState(false);

  const fetchVersions = () => {
    setLoading(true);
    appsAPI.versions(appId)
      .then(r => setVersions(r.data.versions || []))
      .catch(console.error)
      .finally(() => setLoading(false));
  };

  useEffect(fetchVersions, [appId]);

  const handlePublish = async () => {
    setPublishing(true);
    try {
      await appsAPI.publish(appId, { release_notes: releaseNotes });
      setShowPublish(false);
      setReleaseNotes('');
      fetchVersions();
      onRefreshApp();
    } catch { alert('Publish failed'); } finally { setPublishing(false); }
  };

  const handleRestore = async (ver) => {
    if (!confirm(`Restore to version ${ver.version_number}?`)) return;
    try { await appsAPI.restoreVersion(appId, ver.version_number); fetchVersions(); onRefreshApp(); }
    catch { alert('Restore failed'); }
  };

  if (loading) return <div className="loading-page"><div className="spinner" /></div>;

  return (
    <div>
      <div className="flex justify-between items-center" style={{ marginBottom: 12 }}>
        <div>
          <h3 style={{ margin: 0 }}>Versions</h3>
          <div className="text-sm text-muted">Draft: v{app?.draft_version} · Published: {app?.published_version ? `v${app.published_version}` : 'None'}</div>
        </div>
        <button className="btn btn-primary btn-sm" onClick={() => setShowPublish(true)}><Play size={14} /> Publish</button>
      </div>

      {showPublish && (
        <div className="card" style={{ marginBottom: 16, padding: 16, border: '1px solid #3b82f6' }}>
          <div className="form-group">
            <label className="form-label">Release Notes (optional)</label>
            <textarea className="form-input" rows={2} value={releaseNotes} onChange={e => setReleaseNotes(e.target.value)} placeholder="What changed in this version…" />
          </div>
          <div className="flex gap-2">
            <button className="btn btn-primary btn-sm" onClick={handlePublish} disabled={publishing}>{publishing ? 'Publishing…' : 'Publish Now'}</button>
            <button className="btn btn-ghost btn-sm" onClick={() => setShowPublish(false)}>Cancel</button>
          </div>
        </div>
      )}

      <div className="table-wrap">
        <table>
          <thead><tr><th>Version</th><th>Published At</th><th>Published By</th><th>Notes</th><th></th></tr></thead>
          <tbody>
            {versions.map(ver => (
              <tr key={ver.id}>
                <td><span className={`badge ${ver.is_active ? 'green' : 'gray'}`}>v{ver.version_number}{ver.is_active ? ' (active)' : ''}</span></td>
                <td className="text-sm">{new Date(ver.published_at).toLocaleString()}</td>
                <td className="text-sm">{ver.published_by || '—'}</td>
                <td className="text-sm text-muted" style={{ maxWidth: 200, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{ver.release_notes || '—'}</td>
                <td>
                  {!ver.is_active && (
                    <button className="btn btn-ghost btn-sm" title="Restore" onClick={() => handleRestore(ver)}><RotateCcw size={14} /></button>
                  )}
                </td>
              </tr>
            ))}
            {versions.length === 0 && <tr><td colSpan={5} style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No versions published yet</td></tr>}
          </tbody>
        </table>
      </div>
    </div>
  );
}

// ── Execution History tab ─────────────────────────────────────────────────────

function ExecutionTab({ appId }) {
  const [executions, setExecutions] = useState([]);
  const [loading, setLoading] = useState(true);
  const [expanded, setExpanded] = useState(null);

  useEffect(() => {
    setLoading(true);
    appsAPI.executions(appId, { limit: 100 })
      .then(r => setExecutions(r.data.executions || []))
      .catch(console.error)
      .finally(() => setLoading(false));
  }, [appId]);

  if (loading) return <div className="loading-page"><div className="spinner" /></div>;

  return (
    <div>
      <h3 style={{ marginTop: 0 }}>Execution History</h3>
      <div className="table-wrap">
        <table>
          <thead><tr><th>Started</th><th>Triggered By</th><th>Status</th><th>Duration</th><th>Error</th></tr></thead>
          <tbody>
            {executions.map(ex => (
              <>
                <tr key={ex.id} style={{ cursor: ex.error_message ? 'pointer' : 'default' }}
                  onClick={() => setExpanded(expanded === ex.id ? null : ex.id)}>
                  <td className="text-sm">{new Date(ex.started_at).toLocaleString()}</td>
                  <td className="text-sm">{ex.triggered_by}</td>
                  <td><span className={`badge ${STATUS_COLORS[ex.status] || 'gray'}`}>{ex.status}</span></td>
                  <td className="text-sm">{duration(ex.started_at, ex.completed_at)}</td>
                  <td className="text-sm text-muted" style={{ maxWidth: 200, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                    {ex.error_message || '—'}
                  </td>
                </tr>
                {expanded === ex.id && ex.error_message && (
                  <tr key={`${ex.id}-detail`}>
                    <td colSpan={5} style={{ background: '#1a1a1a', padding: 12, fontFamily: 'monospace', fontSize: 12, color: '#ef4444', whiteSpace: 'pre-wrap' }}>
                      {ex.error_message}
                    </td>
                  </tr>
                )}
              </>
            ))}
            {executions.length === 0 && <tr><td colSpan={5} style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No executions yet</td></tr>}
          </tbody>
        </table>
      </div>
    </div>
  );
}

// ── Main page ─────────────────────────────────────────────────────────────────

const TABS = ['Details', 'Steps & Connections', 'Triggers', 'Versions', 'Execution History'];

export default function AppsPage() {
  const [apps, setApps] = useState([]);
  const [loading, setLoading] = useState(true);
  const [selected, setSelected] = useState(null);
  const [tab, setTab] = useState('Details');
  const [modal, setModal] = useState(null);

  const fetchApps = () => {
    setLoading(true);
    appsAPI.list()
      .then(r => {
        const data = r.data;
        setApps(Array.isArray(data) ? data : data.apps || []);
      })
      .catch(console.error)
      .finally(() => setLoading(false));
  };

  useEffect(fetchApps, []);

  const refreshSelected = () => {
    if (!selected) return;
    appsAPI.get(selected.id)
      .then(r => {
        const updated = r.data.app || r.data;
        setSelected(updated);
        setApps(prev => prev.map(a => a.id === updated.id ? updated : a));
      })
      .catch(console.error);
  };

  const handleDelete = async (id) => {
    if (!confirm('Delete this app?')) return;
    try {
      await appsAPI.delete(id);
      if (selected?.id === id) setSelected(null);
      fetchApps();
    } catch { alert('Delete failed'); }
  };

  return (
    <div style={{ display: 'flex', gap: 24, height: '100%' }}>
      {/* Left: App list */}
      <div style={{ width: 280, flexShrink: 0 }}>
        <div className="flex justify-between items-center" style={{ marginBottom: 12 }}>
          <h2 style={{ margin: 0 }}>Apps</h2>
          <button className="btn btn-primary btn-sm" onClick={() => setModal({})}><Plus size={14} /></button>
        </div>
        <AppDataBanner />
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
            {apps.map(app => (
              <div key={app.id}
                className={`card ${selected?.id === app.id ? 'selected' : ''}`}
                style={{ padding: '10px 14px', cursor: 'pointer', borderLeft: selected?.id === app.id ? '3px solid #3b82f6' : '3px solid transparent' }}
                onClick={() => { setSelected(app); setTab('Details'); }}>
                <div className="flex justify-between items-center">
                  <div style={{ fontWeight: 500, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                    {app.icon && <span style={{ marginRight: 6 }}>{app.icon}</span>}{app.name}
                  </div>
                  <div className="flex gap-1">
                    <button className="btn btn-ghost btn-sm" onClick={e => { e.stopPropagation(); setModal(app); }}><Pencil size={12} /></button>
                    <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={e => { e.stopPropagation(); handleDelete(app.id); }}><Trash2 size={12} /></button>
                  </div>
                </div>
                <div style={{ display: 'flex', gap: 6, marginTop: 4 }}>
                  <span className={`badge ${app.is_active ? 'green' : 'gray'}`} style={{ fontSize: 10 }}>{app.is_active ? 'Active' : 'Inactive'}</span>
                  {app.show_in_menu && <span className="badge blue" style={{ fontSize: 10 }}>Menu</span>}
                  {app.run_as_service && <span className="badge yellow" style={{ fontSize: 10 }}>Service</span>}
                </div>
              </div>
            ))}
            {apps.length === 0 && <div style={{ color: '#71717a', textAlign: 'center', padding: 20 }}>No apps yet</div>}
          </div>
        )}
      </div>

      {/* Right: Detail panel */}
      {selected ? (
        <div style={{ flex: 1, minWidth: 0 }}>
          <div style={{ marginBottom: 16 }}>
            <h2 style={{ margin: 0 }}>{selected.icon && <span style={{ marginRight: 8 }}>{selected.icon}</span>}{selected.name}</h2>
            <div className="text-sm text-muted">{selected.description || 'No description'}</div>
          </div>

          {/* Tabs */}
          <div style={{ display: 'flex', gap: 4, borderBottom: '1px solid #27272a', marginBottom: 20 }}>
            {TABS.map(t => (
              <button key={t} onClick={() => setTab(t)}
                style={{ padding: '8px 14px', background: 'none', border: 'none', cursor: 'pointer', borderBottom: tab === t ? '2px solid #3b82f6' : '2px solid transparent', color: tab === t ? '#3b82f6' : '#a1a1aa', fontWeight: tab === t ? 600 : 400, fontSize: 13 }}>
                {t}
              </button>
            ))}
          </div>

          <div className="card" style={{ padding: 20 }}>
            {tab === 'Details' && (
              <div>
                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr', gap: 16, marginBottom: 16 }}>
                  {[
                    ['Status', selected.is_active ? '✅ Active' : '❌ Inactive'],
                    ['Show in Menu', selected.show_in_menu ? '✅ Yes' : '—'],
                    ['Run as Service', selected.run_as_service ? '✅ Yes' : '—'],
                    ['Draft Version', `v${selected.draft_version ?? '?'}`],
                    ['Published Version', selected.published_version ? `v${selected.published_version}` : 'Never published'],
                  ].map(([label, val]) => (
                    <div key={label}>
                      <div className="text-sm text-muted">{label}</div>
                      <div style={{ fontWeight: 500 }}>{val}</div>
                    </div>
                  ))}
                </div>
                <button className="btn btn-ghost btn-sm" onClick={() => setModal(selected)}><Pencil size={14} /> Edit Details</button>
              </div>
            )}
            {tab === 'Steps & Connections' && <StepsTab appId={selected.id} />}
            {tab === 'Triggers' && <TriggersTab appId={selected.id} />}
            {tab === 'Versions' && <VersionsTab appId={selected.id} app={selected} onRefreshApp={refreshSelected} />}
            {tab === 'Execution History' && <ExecutionTab appId={selected.id} />}
          </div>
        </div>
      ) : (
        <div style={{ flex: 1, display: 'flex', alignItems: 'center', justifyContent: 'center', color: '#71717a' }}>
          Select an app to view details
        </div>
      )}

      {modal !== null && (
        <AppFormModal
          app={modal?.id ? modal : undefined}
          onClose={() => setModal(null)}
          onSave={() => { setModal(null); fetchApps(); if (selected && modal?.id === selected.id) refreshSelected(); }}
        />
      )}
    </div>
  );
}
