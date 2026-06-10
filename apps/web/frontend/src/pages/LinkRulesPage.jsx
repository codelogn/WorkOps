import { useState, useEffect } from 'react';
import { linkRulesAPI, linksAPI } from '../api/client';
import { Plus, Pencil, Trash2, X, ToggleLeft, ToggleRight, GripVertical } from 'lucide-react';

// ── Constants ─────────────────────────────────────────────────────────────────

const TRIGGER_EVENTS = [
  { value: 0, label: 'On Open' },
  { value: 1, label: 'On Create' },
  { value: 2, label: 'On Update' },
  { value: 3, label: 'On Delete' },
];

const ACTION_TYPES = [
  { value: 0, label: 'Toast Notification' },
  { value: 1, label: 'Balloon Notification' },
  { value: 2, label: 'Sound' },
  { value: 3, label: 'Text-to-Speech' },
  { value: 4, label: 'Screen Flash' },
  { value: 5, label: 'Webhook' },
  { value: 6, label: 'Email' },
  { value: 7, label: 'Telegram' },
  { value: 8, label: 'Custom Overlay' },
];

const OPERATORS = ['Contains', 'NotContains', 'Equals', 'NotEquals', 'GreaterThan', 'LessThan',
  'GreaterOrEqual', 'LessOrEqual', 'StartsWith', 'EndsWith', 'Matches', 'Exists', 'NotExists', 'Changed'];

const TRIGGER_BADGE_COLORS = { 0: 'blue', 1: 'green', 2: 'yellow', 3: 'red' };

// ── Action config fields by type ──────────────────────────────────────────────

function ActionConfigFields({ type, config, onChange }) {
  const update = (key, val) => {
    try {
      const parsed = config ? JSON.parse(config) : {};
      onChange(JSON.stringify({ ...parsed, [key]: val }));
    } catch {
      onChange(JSON.stringify({ [key]: val }));
    }
  };

  const get = (key) => {
    try { return (config ? JSON.parse(config) : {})[key] || ''; } catch { return ''; }
  };

  if (type === 0 || type === 1) return (
    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 8 }}>
      <div className="form-group"><label className="form-label">Title</label>
        <input className="form-input" value={get('title')} onChange={e => update('title', e.target.value)} /></div>
      <div className="form-group"><label className="form-label">Message</label>
        <input className="form-input" value={get('message')} onChange={e => update('message', e.target.value)} /></div>
    </div>
  );

  if (type === 2) return (
    <div className="form-group"><label className="form-label">Sound File Path</label>
      <input className="form-input" value={get('filePath')} onChange={e => update('filePath', e.target.value)} placeholder="C:\sounds\alert.wav" /></div>
  );

  if (type === 3) return (
    <div className="form-group"><label className="form-label">Text to Speak</label>
      <textarea className="form-input" rows={2} value={get('text')} onChange={e => update('text', e.target.value)} /></div>
  );

  if (type === 5) return (
    <div style={{ display: 'grid', gridTemplateColumns: '2fr 1fr', gap: 8 }}>
      <div className="form-group"><label className="form-label">Webhook URL</label>
        <input className="form-input" value={get('url')} onChange={e => update('url', e.target.value)} /></div>
      <div className="form-group"><label className="form-label">Method</label>
        <select className="form-input" value={get('method') || 'POST'} onChange={e => update('method', e.target.value)}>
          {['POST', 'GET', 'PUT', 'PATCH'].map(m => <option key={m}>{m}</option>)}</select></div>
      <div className="form-group" style={{ gridColumn: '1/-1' }}><label className="form-label">Body Template</label>
        <textarea className="form-input" rows={2} value={get('body')} onChange={e => update('body', e.target.value)} /></div>
    </div>
  );

  if (type === 6) return (
    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 8 }}>
      <div className="form-group"><label className="form-label">To</label>
        <input className="form-input" value={get('to')} onChange={e => update('to', e.target.value)} /></div>
      <div className="form-group"><label className="form-label">Subject</label>
        <input className="form-input" value={get('subject')} onChange={e => update('subject', e.target.value)} /></div>
      <div className="form-group" style={{ gridColumn: '1/-1' }}><label className="form-label">Body</label>
        <textarea className="form-input" rows={2} value={get('body')} onChange={e => update('body', e.target.value)} /></div>
    </div>
  );

  if (type === 7) return (
    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 8 }}>
      <div className="form-group"><label className="form-label">Bot Token</label>
        <input className="form-input" value={get('botToken')} onChange={e => update('botToken', e.target.value)} /></div>
      <div className="form-group"><label className="form-label">Chat ID</label>
        <input className="form-input" value={get('chatId')} onChange={e => update('chatId', e.target.value)} /></div>
      <div className="form-group" style={{ gridColumn: '1/-1' }}><label className="form-label">Message</label>
        <textarea className="form-input" rows={2} value={get('message')} onChange={e => update('message', e.target.value)} /></div>
    </div>
  );

  return (
    <div className="form-group"><label className="form-label">Config (JSON)</label>
      <textarea className="form-input" rows={2} value={config || ''} onChange={e => onChange(e.target.value)}
        style={{ fontFamily: 'monospace', fontSize: 12 }} /></div>
  );
}

// ── Rule modal ────────────────────────────────────────────────────────────────

function defaultAction() {
  return { action_type: 0, action_config_json: '{}', sort_order: 0, is_enabled: true };
}

function defaultCondition() {
  return { field: '', operator: 'Contains', value: '' };
}

function RuleModal({ rule, onClose, onSave }) {
  const isEdit = !!rule?.id;

  const parseConditions = (json) => {
    try { return json ? JSON.parse(json) : []; } catch { return []; }
  };

  const [form, setForm] = useState({
    name: rule?.name || '',
    description: rule?.description || '',
    is_enabled: rule?.is_enabled ?? true,
    trigger_event: rule?.trigger_event ?? 0,
    link_id: rule?.link_id ?? '',
    condition_logic: rule?.condition_logic || 'AND',
    priority: rule?.priority ?? 0,
  });
  const [conditions, setConditions] = useState(parseConditions(rule?.conditions_json));
  const [actions, setActions] = useState(rule?.actions?.length ? rule.actions : [defaultAction()]);
  const [linkSearch, setLinkSearch] = useState('');
  const [linkResults, setLinkResults] = useState([]);
  const [selectedLinkName, setSelectedLinkName] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const searchLinks = async (q) => {
    if (!q.trim()) { setLinkResults([]); return; }
    try {
      const r = await linksAPI.search(q);
      setLinkResults((r.data.links || r.data || []).slice(0, 8));
    } catch { setLinkResults([]); }
  };

  useEffect(() => {
    const t = setTimeout(() => searchLinks(linkSearch), 300);
    return () => clearTimeout(t);
  }, [linkSearch]);

  const handleSubmit = async (e) => {
    e.preventDefault();
    setSaving(true);
    setError('');
    try {
      const payload = {
        ...form,
        link_id: form.link_id || null,
        conditions_json: JSON.stringify(conditions),
        actions: actions.map((a, i) => ({ ...a, sort_order: i })),
      };
      if (isEdit) await linkRulesAPI.update(rule.id, payload);
      else await linkRulesAPI.create(payload);
      onSave();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to save');
    } finally {
      setSaving(false);
    }
  };

  const updateCondition = (i, key, val) => {
    const updated = [...conditions];
    updated[i] = { ...updated[i], [key]: val };
    setConditions(updated);
  };

  const updateAction = (i, key, val) => {
    const updated = [...actions];
    updated[i] = { ...updated[i], [key]: val };
    setActions(updated);
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" style={{ maxWidth: 700, maxHeight: '90vh', overflowY: 'auto' }} onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit Rule' : 'New Rule'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          {/* Basic fields */}
          <div style={{ display: 'grid', gridTemplateColumns: '2fr 1fr 1fr', gap: 12 }}>
            <div className="form-group">
              <label className="form-label">Name</label>
              <input className="form-input" value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} required />
            </div>
            <div className="form-group">
              <label className="form-label">Trigger Event</label>
              <select className="form-input" value={form.trigger_event}
                onChange={e => setForm({ ...form, trigger_event: parseInt(e.target.value) })}>
                {TRIGGER_EVENTS.map(t => <option key={t.value} value={t.value}>{t.label}</option>)}
              </select>
            </div>
            <div className="form-group">
              <label className="form-label">Priority</label>
              <input className="form-input" type="number" value={form.priority}
                onChange={e => setForm({ ...form, priority: parseInt(e.target.value) })} />
            </div>
          </div>
          <div className="form-group">
            <label className="form-label">Description</label>
            <textarea className="form-input" rows={2} value={form.description} onChange={e => setForm({ ...form, description: e.target.value })} />
          </div>

          {/* Link scope */}
          <div className="form-group">
            <label className="form-label">Apply to Link (leave empty for all links)</label>
            <div style={{ position: 'relative' }}>
              <input className="form-input" placeholder="Search links…" value={linkSearch}
                onChange={e => { setLinkSearch(e.target.value); if (!e.target.value) { setForm({ ...form, link_id: '' }); setSelectedLinkName(''); } }} />
              {form.link_id && <div className="text-sm text-muted" style={{ marginTop: 4 }}>Selected: {selectedLinkName} (#{form.link_id})</div>}
              {linkResults.length > 0 && (
                <div style={{ position: 'absolute', top: '100%', left: 0, right: 0, background: '#1c1c1e', border: '1px solid #3f3f46', borderRadius: 6, zIndex: 100 }}>
                  {linkResults.map(l => (
                    <div key={l.id} style={{ padding: '8px 12px', cursor: 'pointer', borderBottom: '1px solid #27272a' }}
                      onClick={() => { setForm({ ...form, link_id: l.id }); setSelectedLinkName(l.name); setLinkSearch(''); setLinkResults([]); }}>
                      {l.name}
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>

          {/* Conditions */}
          <div style={{ marginBottom: 16 }}>
            <div className="flex justify-between items-center" style={{ marginBottom: 8 }}>
              <label className="form-label" style={{ margin: 0 }}>Conditions</label>
              <div className="flex gap-2 items-center">
                <select className="form-input" style={{ width: 'auto' }} value={form.condition_logic}
                  onChange={e => setForm({ ...form, condition_logic: e.target.value })}>
                  <option value="AND">AND</option>
                  <option value="OR">OR</option>
                </select>
                <button type="button" className="btn btn-ghost btn-sm"
                  onClick={() => setConditions([...conditions, defaultCondition()])}>
                  <Plus size={14} /> Add
                </button>
              </div>
            </div>
            {conditions.map((cond, i) => (
              <div key={i} style={{ display: 'grid', gridTemplateColumns: '1fr 1fr 1fr auto', gap: 8, marginBottom: 8, alignItems: 'end' }}>
                <div className="form-group" style={{ margin: 0 }}>
                  <input className="form-input" placeholder="Field" value={cond.field}
                    onChange={e => updateCondition(i, 'field', e.target.value)} />
                </div>
                <div className="form-group" style={{ margin: 0 }}>
                  <select className="form-input" value={cond.operator}
                    onChange={e => updateCondition(i, 'operator', e.target.value)}>
                    {OPERATORS.map(op => <option key={op} value={op}>{op}</option>)}
                  </select>
                </div>
                <div className="form-group" style={{ margin: 0 }}>
                  <input className="form-input" placeholder="Value" value={cond.value}
                    onChange={e => updateCondition(i, 'value', e.target.value)} />
                </div>
                <button type="button" className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }}
                  onClick={() => setConditions(conditions.filter((_, j) => j !== i))}>
                  <X size={14} />
                </button>
              </div>
            ))}
            {conditions.length === 0 && <div className="text-sm text-muted">No conditions — rule always fires on trigger</div>}
          </div>

          {/* Actions */}
          <div style={{ marginBottom: 16 }}>
            <div className="flex justify-between items-center" style={{ marginBottom: 8 }}>
              <label className="form-label" style={{ margin: 0 }}>Actions</label>
              <button type="button" className="btn btn-ghost btn-sm"
                onClick={() => setActions([...actions, defaultAction()])}>
                <Plus size={14} /> Add
              </button>
            </div>
            {actions.map((action, i) => (
              <div key={i} style={{ border: '1px solid #27272a', borderRadius: 8, padding: 12, marginBottom: 8 }}>
                <div className="flex justify-between items-center" style={{ marginBottom: 8 }}>
                  <select className="form-input" style={{ width: 'auto' }} value={action.action_type}
                    onChange={e => updateAction(i, 'action_type', parseInt(e.target.value))}>
                    {ACTION_TYPES.map(t => <option key={t.value} value={t.value}>{t.label}</option>)}
                  </select>
                  <div className="flex gap-2 items-center">
                    <label className="form-checkbox" style={{ margin: 0 }}>
                      <input type="checkbox" checked={action.is_enabled}
                        onChange={e => updateAction(i, 'is_enabled', e.target.checked)} /> Enabled
                    </label>
                    <button type="button" className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }}
                      onClick={() => setActions(actions.filter((_, j) => j !== i))}><X size={14} /></button>
                  </div>
                </div>
                <ActionConfigFields
                  type={action.action_type}
                  config={action.action_config_json}
                  onChange={val => updateAction(i, 'action_config_json', val)}
                />
              </div>
            ))}
          </div>

          <div className="form-group">
            <label className="form-checkbox">
              <input type="checkbox" checked={form.is_enabled}
                onChange={e => setForm({ ...form, is_enabled: e.target.checked })} /> Rule Enabled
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

// ── Main page ─────────────────────────────────────────────────────────────────

export default function LinkRulesPage() {
  const [rules, setRules] = useState([]);
  const [loading, setLoading] = useState(true);
  const [modal, setModal] = useState(null);

  const fetchRules = () => {
    setLoading(true);
    linkRulesAPI.list()
      .then(r => setRules(r.data.link_rules || []))
      .catch(console.error)
      .finally(() => setLoading(false));
  };

  useEffect(fetchRules, []);

  const handleDelete = async (id) => {
    if (!confirm('Delete this rule?')) return;
    try { await linkRulesAPI.delete(id); fetchRules(); } catch { alert('Delete failed'); }
  };

  const handleToggle = async (rule) => {
    try { await linkRulesAPI.toggle(rule.id); fetchRules(); } catch { alert('Update failed'); }
  };

  const openForEdit = async (rule) => {
    // Load full rule with actions
    try {
      const r = await linkRulesAPI.get(rule.id);
      setModal(r.data.link_rule || rule);
    } catch { setModal(rule); }
  };

  const triggerLabel = (event) => TRIGGER_EVENTS.find(t => t.value === event)?.label || `Event ${event}`;

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div>
          <h1>Link Rules</h1>
          <p>Automation rules that fire when links are opened, created, updated, or deleted</p>
        </div>
        <button className="btn btn-primary" onClick={() => setModal({})}><Plus size={16} /> Add Rule</button>
      </div>

      <div className="card">
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr><th>Name</th><th>Trigger</th><th>Link Scope</th><th>Actions</th><th>Priority</th><th>Enabled</th><th></th></tr>
              </thead>
              <tbody>
                {rules.map(rule => (
                  <tr key={rule.id}>
                    <td style={{ fontWeight: 500 }}>{rule.name}</td>
                    <td><span className={`badge ${TRIGGER_BADGE_COLORS[rule.trigger_event] || 'gray'}`}>{triggerLabel(rule.trigger_event)}</span></td>
                    <td className="text-sm text-muted">{rule.link_id ? `Link #${rule.link_id}` : 'All links'}</td>
                    <td className="text-sm">{(rule.actions?.length ?? 0)} action{(rule.actions?.length ?? 0) !== 1 ? 's' : ''}</td>
                    <td className="text-sm">{rule.priority}</td>
                    <td>
                      <button className="btn btn-ghost btn-sm" onClick={() => handleToggle(rule)}>
                        {rule.is_enabled
                          ? <ToggleRight size={18} style={{ color: '#22c55e' }} />
                          : <ToggleLeft size={18} style={{ color: '#71717a' }} />}
                      </button>
                    </td>
                    <td>
                      <div className="flex gap-2">
                        <button className="btn btn-ghost btn-sm" onClick={() => openForEdit(rule)}><Pencil size={14} /></button>
                        <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => handleDelete(rule.id)}><Trash2 size={14} /></button>
                      </div>
                    </td>
                  </tr>
                ))}
                {rules.length === 0 && (
                  <tr><td colSpan={7} style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No link rules yet</td></tr>
                )}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {modal !== null && (
        <RuleModal
          rule={modal?.id ? modal : undefined}
          onClose={() => setModal(null)}
          onSave={() => { setModal(null); fetchRules(); }}
        />
      )}
    </>
  );
}
