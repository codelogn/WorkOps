import { useState, useEffect, useCallback } from 'react';
import { useNavigate } from 'react-router-dom';
import { linksAPI, tagsAPI } from '../api/client';
import {
  Plus, Trash2, Search, X, ChevronRight, ChevronDown,
  Folder, Globe, FileText, Terminal, AppWindow, MapPin, StickyNote,
  Clock, CheckSquare, Monitor, Save, FolderOpen, Zap, Presentation,
  Bot, Server, PenTool, Table2, ExternalLink
} from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

// LinkType enum values matching C# LinkType — colors match WinWork desktop app
const LINK_TYPES = [
  { value: 0, label: 'Folder', icon: Folder, bg: '#FFB300' },
  { value: 1, label: 'Web URL', icon: Globe, bg: '#4A90E2' },
  { value: 2, label: 'File Path', icon: FileText, bg: '#7ED321' },
  { value: 3, label: 'Application', icon: AppWindow, bg: '#9C27B0' },
  { value: 4, label: 'Folder Path', icon: FolderOpen, bg: '#FFB300' },
  { value: 5, label: 'Windows Store App', icon: Monitor, bg: '#9C27B0' },
  { value: 6, label: 'System Location', icon: MapPin, bg: '#607D8B' },
  { value: 7, label: 'Notes', icon: StickyNote, bg: '#FF5722' },
  { value: 8, label: 'Terminal', icon: Terminal, bg: '#455A64' },
  { value: 9, label: 'Time (legacy)', icon: Clock, bg: '#F57C00', legacy: true },
  { value: 10, label: 'ToDo', icon: CheckSquare, bg: '#4CAF50' },
  { value: 11, label: 'WebView', icon: Globe, bg: '#14b8a6' },
  { value: 12, label: 'Slideshow', icon: Presentation, bg: '#E91E63' },
  { value: 13, label: 'Sticky Note', icon: StickyNote, bg: '#FFFACD' },
  { value: 14, label: 'Event Automation', icon: Bot, bg: '#795548' },
  { value: 15, label: 'Web Service', icon: Zap, bg: '#2D7DD2' },
  { value: 16, label: 'Terminal Workspace', icon: Terminal, bg: '#1E5A6E' },
  { value: 17, label: 'Server', icon: Server, bg: '#00897B' },
  { value: 18, label: 'Whiteboard', icon: PenTool, bg: '#5C6BC0' },
  { value: 19, label: 'Spreadsheet', icon: Table2, bg: '#43A047' },
];

const CREATE_LINK_TYPES = LINK_TYPES.filter(t => !t.legacy);
const FOLDER_OPEN_TARGETS = ['Explorer', 'PowerShell', 'Git Bash', 'CMD'];
const RECURRENCE_FREQ = [
  { value: 'None', label: 'None' },
  { value: 'Daily', label: 'Daily' },
  { value: 'Weekly', label: 'Weekly' },
  { value: 'Monthly', label: 'Monthly' },
  { value: 'Yearly', label: 'Yearly' },
];

function getTypeInfo(type) {
  return LINK_TYPES.find(t => t.value === type) || LINK_TYPES[0];
}

function parseFolderTargets(csv) {
  if (!csv || !String(csv).trim()) return ['Explorer'];
  return FOLDER_OPEN_TARGETS.filter(t =>
    String(csv).split(',').map(s => s.trim().toLowerCase()).includes(t.toLowerCase())
  );
}

function parseRecurrence(json) {
  try {
    const r = json ? JSON.parse(json) : null;
    return {
      freq: r?.freq || 'None',
      interval: r?.interval ?? 1,
    };
  } catch {
    return { freq: 'None', interval: 1 };
  }
}

function buildRecurrenceJson(freq, interval) {
  if (!freq || freq === 'None') return null;
  return JSON.stringify({ v: 1, freq, interval: Math.max(1, Number(interval) || 1) });
}

// Icon badge matching WinWork desktop app style (colored rounded square with white icon)
function TypeBadge({ type, size = 20 }) {
  const info = getTypeInfo(type);
  const Icon = info.icon;
  return (
    <span
      className="type-badge"
      style={{ width: size, height: size, background: info.bg }}
    >
      <Icon size={Math.round(size * 0.65)} />
    </span>
  );
}

// ── Tree Node Component ──
function TreeNode({ link, selectedId, onSelect, onToggle, expandedIds, depth = 0 }) {
  const hasChildren = link.children && link.children.length > 0;
  const isExpanded = expandedIds.has(link.id);
  const isSelected = selectedId === link.id;

  return (
    <>
      <div
        className={`tree-node ${isSelected ? 'tree-node-selected' : ''}`}
        style={{ paddingLeft: 8 + depth * 16 }}
        onClick={() => onSelect(link)}
      >
        <span
          className="tree-toggle"
          onClick={(e) => { e.stopPropagation(); if (hasChildren) onToggle(link.id); }}
          style={{ visibility: hasChildren ? 'visible' : 'hidden' }}
        >
          {isExpanded ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
        </span>
        <TypeBadge type={link.type} size={18} />
        <span className="tree-node-label" title={link.name}>{link.name || 'Untitled'}</span>
      </div>
      {hasChildren && isExpanded && link.children.map(child => (
        <TreeNode
          key={child.id}
          link={child}
          selectedId={selectedId}
          onSelect={onSelect}
          onToggle={onToggle}
          expandedIds={expandedIds}
          depth={depth + 1}
        />
      ))}
    </>
  );
}

// ── Terminals Config Editor ──
const LOCAL_SHELLS = ['PowerShell', 'Cmd', 'Pwsh', 'Wsl'];

function TerminalsConfigEditor({ value, onChange }) {
  const parse = (v) => { try { return v ? JSON.parse(v) : { profiles: [] }; } catch { return { profiles: [] }; } };
  const [cfg, setCfg] = useState(() => parse(value));

  const update = (newCfg) => { setCfg(newCfg); onChange(JSON.stringify(newCfg)); };

  const addProfile = () => update({ ...cfg, profiles: [...(cfg.profiles || []), { id: crypto.randomUUID(), name: 'New Profile', mode: 'Local', order: (cfg.profiles || []).length }] });
  const removeProfile = (i) => update({ ...cfg, profiles: cfg.profiles.filter((_, j) => j !== i) });
  const updateProfile = (i, key, val) => {
    const profiles = [...(cfg.profiles || [])];
    profiles[i] = { ...profiles[i], [key]: val };
    update({ ...cfg, profiles });
  };

  return (
    <div className="form-group">
      <div className="flex justify-between items-center" style={{ marginBottom: 8 }}>
        <label className="form-label" style={{ margin: 0 }}>Terminal Profiles</label>
        <button type="button" className="btn btn-ghost btn-sm" onClick={addProfile}>+ Add Profile</button>
      </div>
      {(cfg.profiles || []).map((p, i) => (
        <div key={i} style={{ border: '1px solid #27272a', borderRadius: 8, padding: 12, marginBottom: 8 }}>
          <div style={{ display: 'grid', gridTemplateColumns: '2fr 1fr auto', gap: 8, alignItems: 'end' }}>
            <div className="form-group" style={{ margin: 0 }}>
              <label className="form-label">Name</label>
              <input className="form-input" value={p.name} onChange={e => updateProfile(i, 'name', e.target.value)} />
            </div>
            <div className="form-group" style={{ margin: 0 }}>
              <label className="form-label">Mode</label>
              <select className="form-input" value={p.mode || 'Local'} onChange={e => updateProfile(i, 'mode', e.target.value)}>
                <option value="Local">Local</option>
                <option value="SSH">SSH</option>
              </select>
            </div>
            <button type="button" className="btn btn-ghost btn-sm" style={{ color: '#ef4444', marginBottom: 0 }} onClick={() => removeProfile(i)}>✕</button>
          </div>
          {(p.mode || 'Local') === 'Local' && (
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 8, marginTop: 8 }}>
              <div className="form-group" style={{ margin: 0 }}>
                <label className="form-label">Shell</label>
                <select className="form-input" value={p.shell || 'PowerShell'} onChange={e => updateProfile(i, 'shell', e.target.value)}>
                  {LOCAL_SHELLS.map(s => <option key={s}>{s}</option>)}
                </select>
              </div>
              <div className="form-group" style={{ margin: 0 }}>
                <label className="form-label">Startup Directory</label>
                <input className="form-input" value={p.startup_directory || ''} onChange={e => updateProfile(i, 'startup_directory', e.target.value)} placeholder="C:\Users\..." />
              </div>
            </div>
          )}
          {p.mode === 'SSH' && (
            <div style={{ display: 'grid', gridTemplateColumns: '2fr 1fr 1fr', gap: 8, marginTop: 8 }}>
              <div className="form-group" style={{ margin: 0 }}>
                <label className="form-label">Host</label>
                <input className="form-input" value={p.host || ''} onChange={e => updateProfile(i, 'host', e.target.value)} />
              </div>
              <div className="form-group" style={{ margin: 0 }}>
                <label className="form-label">Port</label>
                <input className="form-input" type="number" value={p.port || 22} onChange={e => updateProfile(i, 'port', parseInt(e.target.value))} />
              </div>
              <div className="form-group" style={{ margin: 0 }}>
                <label className="form-label">Username</label>
                <input className="form-input" value={p.username || ''} onChange={e => updateProfile(i, 'username', e.target.value)} />
              </div>
            </div>
          )}
        </div>
      ))}
      {!cfg.profiles?.length && <div className="text-sm text-muted">No profiles. Click "+ Add Profile" to create one.</div>}
    </div>
  );
}

// ── Slideshow Config Editor ──
const LAYOUTS = [
  { value: 0, label: 'Full Screen' },
  { value: 1, label: '2 Columns' },
  { value: 2, label: '2 Rows' },
  { value: 3, label: '4 Squares' },
];
const PANEL_COUNT = [1, 2, 2, 4];

function SlideshowConfigEditor({ value, onChange }) {
  const parse = (v) => { try { return v ? JSON.parse(v) : { layout: 0, panels: [{ urls: [], refresh_interval_seconds: 30 }] }; } catch { return { layout: 0, panels: [] }; } };
  const [cfg, setCfg] = useState(() => parse(value));

  const update = (newCfg) => { setCfg(newCfg); onChange(JSON.stringify(newCfg)); };

  const setLayout = (layout) => {
    const count = PANEL_COUNT[layout] || 1;
    const panels = Array.from({ length: count }, (_, i) => cfg.panels[i] || { urls: [''], refresh_interval_seconds: 30 });
    update({ ...cfg, layout: parseInt(layout), panels });
  };

  const updatePanel = (pi, key, val) => {
    const panels = [...cfg.panels];
    panels[pi] = { ...panels[pi], [key]: val };
    update({ ...cfg, panels });
  };

  const updateUrl = (pi, ui, val) => {
    const urls = [...(cfg.panels[pi]?.urls || [])];
    urls[ui] = val;
    updatePanel(pi, 'urls', urls);
  };

  const addUrl = (pi) => updatePanel(pi, 'urls', [...(cfg.panels[pi]?.urls || []), '']);
  const removeUrl = (pi, ui) => updatePanel(pi, 'urls', (cfg.panels[pi]?.urls || []).filter((_, j) => j !== ui));

  return (
    <div className="form-group">
      <label className="form-label">Slideshow Configuration</label>
      <div className="form-group">
        <label className="form-label">Layout</label>
        <select className="form-input" style={{ width: 'auto' }} value={cfg.layout ?? 0} onChange={e => setLayout(e.target.value)}>
          {LAYOUTS.map(l => <option key={l.value} value={l.value}>{l.label}</option>)}
        </select>
      </div>
      {(cfg.panels || []).map((panel, pi) => (
        <div key={pi} style={{ border: '1px solid #27272a', borderRadius: 8, padding: 12, marginBottom: 8 }}>
          <div style={{ fontWeight: 600, fontSize: 12, marginBottom: 8, color: '#a1a1aa' }}>Panel {pi + 1}</div>
          <div className="form-group" style={{ marginBottom: 8 }}>
            <label className="form-label">Refresh Interval (seconds)</label>
            <input className="form-input" type="number" value={panel.refresh_interval_seconds || 30}
              onChange={e => updatePanel(pi, 'refresh_interval_seconds', parseInt(e.target.value))} style={{ width: 120 }} />
          </div>
          <div className="form-group" style={{ margin: 0 }}>
            <div className="flex justify-between items-center" style={{ marginBottom: 4 }}>
              <label className="form-label" style={{ margin: 0 }}>URLs</label>
              <button type="button" className="btn btn-ghost btn-sm" onClick={() => addUrl(pi)}>+ URL</button>
            </div>
            {(panel.urls || []).map((url, ui) => (
              <div key={ui} style={{ display: 'flex', gap: 8, marginBottom: 4 }}>
                <input className="form-input" value={url} onChange={e => updateUrl(pi, ui, e.target.value)} placeholder="https://..." style={{ flex: 1 }} />
                <button type="button" className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => removeUrl(pi, ui)}>✕</button>
              </div>
            ))}
            {!panel.urls?.length && <div className="text-sm text-muted">No URLs. Click "+ URL" to add.</div>}
          </div>
        </div>
      ))}
    </div>
  );
}

// ── Web Service Config Editor Component ──
function WebServiceConfigEditor({ value, onChange }) {
  const defaultConfig = { method: 'GET', url: '', headers: [], body_type: 'none', body: '', form_fields: [], auth_type: 'none', auth_value: '', api_key_header: 'X-API-Key', timeout_seconds: 30, follow_redirects: true };
  const [config, setConfig] = useState(() => {
    try { return value ? JSON.parse(value) : { ...defaultConfig }; }
    catch { return { ...defaultConfig }; }
  });

  const update = (patch) => {
    const next = { ...config, ...patch };
    setConfig(next);
    onChange(JSON.stringify(next));
  };

  const updateHeader = (idx, field, val) => {
    const headers = [...(config.headers || [])];
    headers[idx] = { ...headers[idx], [field]: val };
    update({ headers });
  };

  const addHeader = () => update({ headers: [...(config.headers || []), { name: '', value: '' }] });
  const removeHeader = (idx) => update({ headers: (config.headers || []).filter((_, i) => i !== idx) });

  const updateFormField = (idx, field, val) => {
    const fields = [...(config.form_fields || [])];
    fields[idx] = { ...fields[idx], [field]: val };
    update({ form_fields: fields });
  };

  const addFormField = () => update({ form_fields: [...(config.form_fields || []), { key: '', value: '' }] });
  const removeFormField = (idx) => update({ form_fields: (config.form_fields || []).filter((_, i) => i !== idx) });

  return (
    <div style={{ border: '1px solid #444', borderRadius: 8, padding: 12, marginBottom: 12 }}>
      <h4 style={{ color: '#FFD700', margin: '0 0 12px' }}>🌍 Web Service Configuration</h4>

      {/* Method + URL */}
      <div style={{ display: 'flex', gap: 8, marginBottom: 8 }}>
        <select className="form-input" style={{ width: 100 }} value={config.method} onChange={e => update({ method: e.target.value })}>
          {['GET', 'POST', 'PUT', 'PATCH', 'DELETE', 'HEAD', 'OPTIONS'].map(m => <option key={m} value={m}>{m}</option>)}
        </select>
        <input className="form-input" style={{ flex: 1 }} placeholder="https://api.example.com/endpoint" value={config.url || ''} onChange={e => update({ url: e.target.value })} />
      </div>

      {/* Headers */}
      <label className="form-label">Headers</label>
      {(config.headers || []).map((h, i) => (
        <div key={i} style={{ display: 'flex', gap: 4, marginBottom: 4 }}>
          <input className="form-input" style={{ flex: 1 }} placeholder="Name" value={h.name || ''} onChange={e => updateHeader(i, 'name', e.target.value)} />
          <input className="form-input" style={{ flex: 1 }} placeholder="Value" value={h.value || ''} onChange={e => updateHeader(i, 'value', e.target.value)} />
          <button type="button" onClick={() => removeHeader(i)} style={{ background: 'none', border: 'none', color: '#f55', cursor: 'pointer' }}>✕</button>
        </div>
      ))}
      <button type="button" onClick={addHeader} style={{ background: 'none', border: '1px solid #555', color: '#aaa', padding: '2px 8px', borderRadius: 4, cursor: 'pointer', marginBottom: 8 }}>+ Header</button>

      {/* Auth */}
      <label className="form-label">Authentication</label>
      <select className="form-input" style={{ marginBottom: 8 }} value={config.auth_type || 'none'} onChange={e => update({ auth_type: e.target.value })}>
        <option value="none">None</option>
        <option value="bearer">Bearer Token</option>
        <option value="basic">Basic Auth</option>
        <option value="apikey">API Key</option>
      </select>
      {config.auth_type && config.auth_type !== 'none' && (
        <input className="form-input" style={{ marginBottom: 8 }} placeholder={config.auth_type === 'basic' ? 'user:password' : 'Token/Key value'} value={config.auth_value || ''} onChange={e => update({ auth_value: e.target.value })} />
      )}
      {config.auth_type === 'apikey' && (
        <input className="form-input" style={{ marginBottom: 8 }} placeholder="Header name (e.g. X-API-Key)" value={config.api_key_header || 'X-API-Key'} onChange={e => update({ api_key_header: e.target.value })} />
      )}

      {/* Body */}
      <label className="form-label">Body Type</label>
      <select className="form-input" style={{ marginBottom: 8 }} value={config.body_type || 'none'} onChange={e => update({ body_type: e.target.value })}>
        <option value="none">None</option>
        <option value="json">JSON</option>
        <option value="form">Form Data</option>
        <option value="text">Raw Text</option>
        <option value="xml">XML</option>
      </select>
      {(config.body_type === 'json' || config.body_type === 'text' || config.body_type === 'xml') && (
        <textarea className="form-input" rows={4} style={{ marginBottom: 8 }} placeholder="Request body" value={config.body || ''} onChange={e => update({ body: e.target.value })} />
      )}
      {config.body_type === 'form' && (
        <>
          {(config.form_fields || []).map((f, i) => (
            <div key={i} style={{ display: 'flex', gap: 4, marginBottom: 4 }}>
              <input className="form-input" style={{ flex: 1 }} placeholder="Key" value={f.key || ''} onChange={e => updateFormField(i, 'key', e.target.value)} />
              <input className="form-input" style={{ flex: 1 }} placeholder="Value" value={f.value || ''} onChange={e => updateFormField(i, 'value', e.target.value)} />
              <button type="button" onClick={() => removeFormField(i)} style={{ background: 'none', border: 'none', color: '#f55', cursor: 'pointer' }}>✕</button>
            </div>
          ))}
          <button type="button" onClick={addFormField} style={{ background: 'none', border: '1px solid #555', color: '#aaa', padding: '2px 8px', borderRadius: 4, cursor: 'pointer', marginBottom: 8 }}>+ Field</button>
        </>
      )}

      {/* Options */}
      <div style={{ display: 'flex', gap: 12, alignItems: 'center', marginBottom: 8 }}>
        <label className="form-label" style={{ margin: 0 }}>Timeout (s)</label>
        <input className="form-input" type="number" style={{ width: 70 }} value={config.timeout_seconds ?? 30} onChange={e => update({ timeout_seconds: Number(e.target.value) })} />
        <label className="form-checkbox" style={{ margin: 0 }}>
          <input type="checkbox" checked={config.follow_redirects !== false} onChange={e => update({ follow_redirects: e.target.checked })} />
          Follow Redirects
        </label>
      </div>
    </div>
  );
}

// ── Edit Panel Component ──
const buildForm = (link) => ({
  name: link?.name || '',
  description: link?.description || '',
  notes: link?.notes || '',
  url: link?.url || '',
  type: link?.type ?? 0,
  command: link?.command || '',
  terminal_type: link?.terminal_type || '',
  cron_schedule: link?.cron_schedule || '',
  enable_cron_schedule: link?.enable_cron_schedule || false,
  parent_id: link?.parent_id || '',
  sort_order: link?.sort_order ?? 0,
  icon_path: link?.icon_path || '',
  is_hotclick: link?.is_hotclick || false,
  is_win_start_enabled: link?.is_win_start_enabled || false,
  enable_reminder: link?.enable_reminder || false,
  minutes_interval: link?.minutes_interval ?? 0,
  notification_type: link?.notification_type ?? 0,
  status: link?.status || '',
  tray_menu_placement: link?.tray_menu_placement || '',
  start_at: link?.start_at ? link.start_at.slice(0, 16) : '',
  notify_before_minutes: link?.notify_before_minutes ?? 15,
  folder_open_targets: link?.folder_open_targets || 'Explorer',
  sticky_note_color: link?.sticky_note_color || '#FFFACD',
  sticky_note_font_color: link?.sticky_note_font_color || '#333311',
  sticky_note_font_family: link?.sticky_note_font_family || 'Segoe UI',
  sticky_note_font_size: link?.sticky_note_font_size || 14,
  sticky_note_pinned: link?.sticky_note_pinned || false,
  web_service_config_json: link?.web_service_config_json || '',
  terminals_config_json: link?.terminals_config_json || '',
  slideshow_config_json: link?.slideshow_config_json || '',
  event_automation_config_json: link?.event_automation_config_json || '',
  server_config_json: link?.server_config_json || '',
  whiteboard_config_json: link?.whiteboard_config_json || '',
  spreadsheet_config_json: link?.spreadsheet_config_json || '',
  spreadsheet_search_text: link?.spreadsheet_search_text || '',
  recurrence_rule_json: link?.recurrence_rule_json || null,
  _recurrence: parseRecurrence(link?.recurrence_rule_json),
  tag_ids: link?.tags ? link.tags.map(t => t.id) : [],
});

function EditPanel({ link, allLinks, allTags, onSave, onDelete, onClose }) {
  const navigate = useNavigate();
  const [form, setForm] = useState(() => buildForm(link));
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const [success, setSuccess] = useState('');

  useEffect(() => {
    setForm(buildForm(link));
    setError('');
    setSuccess('');
  }, [link]);

  const handleChange = (field, value) => {
    setForm(f => ({ ...f, [field]: value }));
  };

  const handleRecurrenceChange = (key, value) => {
    setForm(f => {
      const next = { ...f._recurrence, [key]: value };
      return {
        ...f,
        _recurrence: next,
        recurrence_rule_json: buildRecurrenceJson(next.freq, next.interval),
      };
    });
  };

  const toggleFolderTarget = (target) => {
    setForm(f => {
      const current = parseFolderTargets(f.folder_open_targets);
      const next = current.includes(target)
        ? current.filter(t => t !== target)
        : [...current, target];
      const ordered = FOLDER_OPEN_TARGETS.filter(t => next.includes(t));
      return { ...f, folder_open_targets: (ordered.length ? ordered : ['Explorer']).join(',') };
    });
  };

  const handleSubmit = async (e) => {
    e.preventDefault();
    setSaving(true);
    setError('');
    setSuccess('');
    try {
      const { _recurrence, ...rest } = form;
      const payload = { ...rest };
      if (!payload.parent_id) payload.parent_id = null;
      if (payload.start_at) {
        payload.start_at = new Date(payload.start_at).toISOString();
      } else {
        payload.start_at = null;
      }
      if (link.id) {
        await linksAPI.update(link.id, payload);
      } else {
        await linksAPI.create(payload);
      }
      setSuccess('Saved successfully');
      setTimeout(() => setSuccess(''), 2000);
      onSave();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to save');
    } finally {
      setSaving(false);
    }
  };

  // Flatten tree for parent dropdown
  const flatLinks = [];
  const flatten = (items, depth = 0) => {
    for (const item of items) {
      if (item.id !== link?.id) { // Don't allow selecting self as parent
        flatLinks.push({ id: item.id, name: item.name, depth, type: item.type });
      }
      if (item.children) flatten(item.children, depth + 1);
    }
  };
  flatten(allLinks);

  const typeInfo = getTypeInfo(form.type);

  return (
    <div className="edit-panel">
      <div className="edit-panel-header">
        <h2 style={{ margin: 0, fontSize: '1.1rem', fontWeight: 600, color: '#fafafa' }}>
          {link.id ? 'Edit Item' : 'New Item'}
        </h2>
        <button className="btn btn-primary btn-sm" onClick={handleSubmit} disabled={saving}>
          <Save size={14} /> {saving ? 'Saving...' : 'Save'}
        </button>
      </div>

      {error && <div className="login-error">{error}</div>}
      {success && <div style={{ background: '#052e16', border: '1px solid #166534', color: '#4ade80', padding: '8px 12px', borderRadius: 8, marginBottom: 12, fontSize: '0.85rem' }}>{success}</div>}

      <form onSubmit={handleSubmit} className="edit-form">
        {/* Name */}
        <div className="form-group">
          <label className="form-label">Name *</label>
          <input className="form-input" value={form.name} onChange={e => handleChange('name', e.target.value)} required />
        </div>

        {/* Description */}
        <div className="form-group">
          <label className="form-label">Description</label>
          <textarea className="form-input" rows={3} value={form.description} onChange={e => handleChange('description', e.target.value)} />
        </div>

        {/* Type */}
        <div className="form-group">
          <label className="form-label">Type</label>
          <div style={{ background: typeInfo.bg, color: '#fff', padding: '8px 12px', borderRadius: 6, fontSize: '0.85rem', fontWeight: 500, display: 'flex', alignItems: 'center', gap: 8 }}>
            <TypeBadge type={form.type} size={22} />
            <select
              style={{ background: 'transparent', border: 'none', color: 'inherit', width: '100%', fontSize: 'inherit', fontWeight: 'inherit', cursor: 'pointer' }}
              value={form.type}
              onChange={e => handleChange('type', parseInt(e.target.value))}
            >
              {(form.type === 9 ? LINK_TYPES : CREATE_LINK_TYPES).map(t => (
                <option key={t.value} value={t.value} style={{ color: '#000' }}>{t.label}</option>
              ))}
            </select>
          </div>
        </div>

        {/* URL — show for relevant types */}
        {[1, 11].includes(form.type) && (
          <div className="form-group">
            <label className="form-label">URL</label>
            <input className="form-input" value={form.url} onChange={e => handleChange('url', e.target.value)} placeholder="https://..." />
          </div>
        )}

        {/* File/Folder Path — show for file/folder types */}
        {[2, 4].includes(form.type) && (
          <div className="form-group">
            <label className="form-label">Path</label>
            <input className="form-input" value={form.url} onChange={e => handleChange('url', e.target.value)} placeholder="C:\path\to\..." />
          </div>
        )}

        {/* Folder Path — open-with targets */}
        {form.type === 4 && (
          <div className="form-group">
            <label className="form-label">Open With</label>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: 10 }}>
              {FOLDER_OPEN_TARGETS.map(t => {
                const selected = parseFolderTargets(form.folder_open_targets).includes(t);
                return (
                  <label key={t} className="form-checkbox" style={{ margin: 0 }}>
                    <input type="checkbox" checked={selected} onChange={() => toggleFolderTarget(t)} />
                    {t}
                  </label>
                );
              })}
            </div>
            <div className="text-muted text-sm" style={{ marginTop: 4 }}>
              Desktop opens the folder in each selected target. Empty defaults to Explorer.
            </div>
          </div>
        )}

        {/* Command — show for terminal/application */}
        {[3, 5, 6, 8].includes(form.type) && (
          <>
            <div className="form-group">
              <label className="form-label">Command / Executable</label>
              <input className="form-input" value={form.command} onChange={e => handleChange('command', e.target.value)} />
            </div>
            {form.type === 8 && (
              <div className="form-group">
                <label className="form-label">Terminal Type</label>
                <input className="form-input" value={form.terminal_type} onChange={e => handleChange('terminal_type', e.target.value)} placeholder="powershell, cmd, bash..." />
              </div>
            )}
          </>
        )}

        {/* Notes — show for Notes and Sticky Note types */}
        {[7, 13].includes(form.type) && (
          <div className="form-group">
            <label className="form-label">Notes Content</label>
            <textarea className="form-input" rows={8} value={form.notes} onChange={e => handleChange('notes', e.target.value)} />
          </div>
        )}

        {/* ToDo fields */}
        {(form.type === 10 || form.type === 9) && (
          <>
            <div className="form-group">
              <label className="form-label">Status</label>
              <select className="form-input" value={form.status} onChange={e => handleChange('status', e.target.value)}>
                <option value="">Pending</option>
                <option value="in-progress">In Progress</option>
                <option value="done">Done</option>
                <option value="cancelled">Cancelled</option>
              </select>
            </div>
            <div className="form-group">
              <label className="form-label">Due / Start At</label>
              <input className="form-input" type="datetime-local" value={form.start_at} onChange={e => handleChange('start_at', e.target.value)} />
            </div>
            <div className="form-group">
              <label className="form-checkbox">
                <input type="checkbox" checked={form.enable_reminder} onChange={e => handleChange('enable_reminder', e.target.checked)} />
                Enable Reminder
              </label>
            </div>
            {form.enable_reminder && (
              <div className="form-group">
                <label className="form-label">Notify Before (minutes)</label>
                <input className="form-input" type="number" min="0" value={form.notify_before_minutes}
                  onChange={e => handleChange('notify_before_minutes', parseInt(e.target.value) || 0)} />
              </div>
            )}
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
              <div className="form-group">
                <label className="form-label">Recurrence</label>
                <select className="form-input" value={form._recurrence.freq}
                  onChange={e => handleRecurrenceChange('freq', e.target.value)}>
                  {RECURRENCE_FREQ.map(r => <option key={r.value} value={r.value}>{r.label}</option>)}
                </select>
              </div>
              {form._recurrence.freq !== 'None' && (
                <div className="form-group">
                  <label className="form-label">Every N</label>
                  <input className="form-input" type="number" min="1" value={form._recurrence.interval}
                    onChange={e => handleRecurrenceChange('interval', e.target.value)} />
                </div>
              )}
            </div>
          </>
        )}

        {/* Sticky Note Settings */}
        {form.type === 13 && (
          <>
            <div className="form-group">
              <label className="form-label">Background Color</label>
              <select className="form-input" value={form.sticky_note_color} onChange={e => handleChange('sticky_note_color', e.target.value)}>
                <option value="#FFFACD">Yellow</option>
                <option value="#FFB6C1">Pink</option>
                <option value="#98FB98">Green</option>
                <option value="#ADD8E6">Blue</option>
                <option value="#DDA0DD">Purple</option>
                <option value="#FFE4B5">Orange</option>
                <option value="#FFFFFF">White</option>
              </select>
            </div>
            <div className="form-group">
              <label className="form-label">Font Color</label>
              <input className="form-input" type="color" value={form.sticky_note_font_color || '#333311'}
                onChange={e => handleChange('sticky_note_font_color', e.target.value)} />
            </div>
            <div className="form-group">
              <label className="form-label">Font</label>
              <select className="form-input" value={form.sticky_note_font_family} onChange={e => handleChange('sticky_note_font_family', e.target.value)}>
                {['Segoe UI', 'Consolas', 'Arial', 'Times New Roman', 'Comic Sans MS', 'Calibri', 'Verdana'].map(f => (
                  <option key={f} value={f}>{f}</option>
                ))}
              </select>
            </div>
            <div className="form-group">
              <label className="form-label">Font Size</label>
              <select className="form-input" value={form.sticky_note_font_size} onChange={e => handleChange('sticky_note_font_size', Number(e.target.value))}>
                {[10, 12, 14, 16, 18, 20, 24].map(s => (
                  <option key={s} value={s}>{s}</option>
                ))}
              </select>
            </div>
            <div className="form-group">
              <label className="form-checkbox">
                <input type="checkbox" checked={form.sticky_note_pinned} onChange={e => handleChange('sticky_note_pinned', e.target.checked)} />
                Pin (always on top on desktop)
              </label>
            </div>
          </>
        )}

        {/* Web Service Config */}
        {form.type === 15 && (
          <WebServiceConfigEditor
            value={form.web_service_config_json}
            onChange={val => handleChange('web_service_config_json', val)}
          />
        )}

        {/* Terminals Config (type 8=Terminal, 16=Terminals) */}
        {(form.type === 8 || form.type === 16) && (
          <TerminalsConfigEditor
            value={form.terminals_config_json}
            onChange={val => handleChange('terminals_config_json', val)}
          />
        )}

        {/* Slideshow Config (type 12=Slideshow) */}
        {form.type === 12 && (
          <SlideshowConfigEditor
            value={form.slideshow_config_json}
            onChange={val => handleChange('slideshow_config_json', val)}
          />
        )}

        {/* Event Automation Config (type 14=EventAutomation) */}
        {form.type === 14 && (
          <div className="form-group">
            <label className="form-label">Event Automation Config (JSON)</label>
            <textarea className="form-input" rows={8} value={form.event_automation_config_json || ''}
              onChange={e => handleChange('event_automation_config_json', e.target.value)}
              style={{ fontFamily: 'monospace', fontSize: 12 }}
              placeholder='{"sources": [], "conditions": [], "actions": []}' />
            <div className="text-muted text-sm" style={{ marginTop: 4 }}>
              Edit the event automation config as JSON. Use the WinWork desktop app for the full visual editor.
            </div>
          </div>
        )}

        {/* Server Config (type 17) */}
        {form.type === 17 && (
          <div className="form-group">
            <label className="form-label">Server Config (JSON)</label>
            <textarea className="form-input" rows={8} value={form.server_config_json || ''}
              onChange={e => handleChange('server_config_json', e.target.value)}
              style={{ fontFamily: 'monospace', fontSize: 12 }}
              placeholder='{"os":0,"host":"","port":22,"username":"","authType":0}' />
            <div className="text-muted text-sm" style={{ marginTop: 4 }}>
              SSH/RDP connection details. Credentials stay on the desktop secret store.
            </div>
          </div>
        )}

        {/* Whiteboard (type 18) */}
        {form.type === 18 && (
          <div className="form-group">
            <label className="form-label">Whiteboard</label>
            {link.id ? (
              <button
                type="button"
                className="btn btn-primary"
                style={{ width: '100%' }}
                onClick={() => navigate(`/whiteboards/${link.id}`)}
              >
                <ExternalLink size={14} /> Open board
              </button>
            ) : (
              <div className="text-muted text-sm">Save the item first, then open the board editor.</div>
            )}
            <div className="text-muted text-sm" style={{ marginTop: 8 }}>
              Scene data syncs via <code>whiteboard_config_json</code> (same shape as desktop).
            </div>
          </div>
        )}

        {/* Spreadsheet (type 19) */}
        {form.type === 19 && (
          <div className="form-group">
            <label className="form-label">Spreadsheet</label>
            {link.id ? (
              <button
                type="button"
                className="btn btn-primary"
                style={{ width: '100%' }}
                onClick={() => navigate(`/spreadsheets/${link.id}`)}
              >
                <ExternalLink size={14} /> Open spreadsheet
              </button>
            ) : (
              <div className="text-muted text-sm">Save the item first, then open the spreadsheet editor.</div>
            )}
            <div className="text-muted text-sm" style={{ marginTop: 8 }}>
              Grid data syncs via <code>spreadsheet_config_json</code> (same shape as desktop).
            </div>
          </div>
        )}

        {/* Cron Schedule */}
        <div className="form-group">
          <label className="form-checkbox">
            <input type="checkbox" checked={form.enable_cron_schedule} onChange={e => handleChange('enable_cron_schedule', e.target.checked)} />
            Enable Cron Schedule
          </label>
          {form.enable_cron_schedule && (
            <>
              <label className="form-label" style={{ marginTop: 8 }}>Cron Schedule Expression</label>
              <input className="form-input" value={form.cron_schedule} onChange={e => handleChange('cron_schedule', e.target.value)}
                placeholder="*/5 * * * * (every 5 min), 0 9 * * 1 (Mon 9am)" />
              <div className="text-muted text-sm" style={{ marginTop: 4 }}>
                Examples: */5 * * * * (every 5 min), 0 9 * * 1 (Mon 9am), 30 14 * * * (daily 2:30pm)
              </div>
            </>
          )}
        </div>

        {/* Parent Item */}
        <div className="form-group">
          <label className="form-label">Parent Item</label>
          <select className="form-select" value={form.parent_id || ''} onChange={e => handleChange('parent_id', e.target.value ? parseInt(e.target.value) : null)}>
            <option value="">— None (Root Level) —</option>
            {flatLinks.map(item => (
              <option key={item.id} value={item.id}>
                {'\u00A0\u00A0'.repeat(item.depth)}{item.name}
              </option>
            ))}
          </select>
        </div>

        {/* Order */}
        <div className="form-group">
          <label className="form-label">Order</label>
          <input className="form-input" type="number" value={form.sort_order} onChange={e => handleChange('sort_order', parseInt(e.target.value) || 0)} />
          <div className="text-muted text-sm" style={{ marginTop: 4 }}>Lower numbers appear first (e.g., 1, 2, 3...)</div>
        </div>

        {/* Tags */}
        <div className="form-group">
          <label className="form-label">Tags</label>
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6, marginBottom: 8 }}>
            {allTags.map(tag => {
              const selected = form.tag_ids?.includes(tag.id);
              return (
                <span
                  key={tag.id}
                  onClick={() => {
                    const ids = form.tag_ids || [];
                    handleChange('tag_ids', selected ? ids.filter(id => id !== tag.id) : [...ids, tag.id]);
                  }}
                  className={`badge ${selected ? 'blue' : 'gray'}`}
                  style={{ cursor: 'pointer', userSelect: 'none' }}
                >
                  {tag.name}
                </span>
              );
            })}
            {allTags.length === 0 && <span className="text-muted text-sm">No tags available</span>}
          </div>
        </div>

        {/* Hotclick */}
        <div className="form-group">
          <label className="form-checkbox">
            <input type="checkbox" checked={form.is_hotclick} onChange={e => handleChange('is_hotclick', e.target.checked)} />
            <span>Hotclick</span>
          </label>
          <div className="text-muted text-sm">Mark this item for quick access in the Hotclicks panel</div>
        </div>

        {/* System Tray Placement */}
        <div className="form-group">
          <label className="form-label">System Tray Placement</label>
          <input className="form-input" value={form.tray_menu_placement} onChange={e => handleChange('tray_menu_placement', e.target.value)} />
          <div className="text-muted text-sm" style={{ marginTop: 4 }}>Choose where this item appears in the system tray menu</div>
        </div>

        {/* Start with Windows */}
        <div className="form-group">
          <label className="form-checkbox">
            <input type="checkbox" checked={form.is_win_start_enabled} onChange={e => handleChange('is_win_start_enabled', e.target.checked)} />
            <span>Start with Windows</span>
          </label>
          <div className="text-muted text-sm">Launch this item automatically when Windows starts</div>
        </div>

        {/* Reminder */}
        <div className="form-group">
          <label className="form-checkbox">
            <input type="checkbox" checked={form.enable_reminder} onChange={e => handleChange('enable_reminder', e.target.checked)} />
            <span>Enable Reminder Notification</span>
          </label>
          {form.enable_reminder && (
            <div className="grid-2" style={{ marginTop: 8 }}>
              <div>
                <label className="form-label">Minutes Interval</label>
                <input className="form-input" type="number" value={form.minutes_interval} onChange={e => handleChange('minutes_interval', parseInt(e.target.value) || 0)} />
              </div>
              <div>
                <label className="form-label">Notification Type</label>
                <input className="form-input" type="number" value={form.notification_type} onChange={e => handleChange('notification_type', parseInt(e.target.value) || 0)} />
              </div>
            </div>
          )}
          <div className="text-muted text-sm" style={{ marginTop: 4 }}>When enabled, shows Windows toast notifications every X minutes</div>
        </div>

        {/* Status */}
        {![9, 10].includes(form.type) && (
          <div className="form-group">
            <label className="form-label">Status</label>
            <input className="form-input" value={form.status} onChange={e => handleChange('status', e.target.value)} placeholder="e.g., Active, Completed, Pending..." />
          </div>
        )}

        {/* Icon Path */}
        <div className="form-group">
          <label className="form-label">Icon Path</label>
          <input className="form-input" value={form.icon_path} onChange={e => handleChange('icon_path', e.target.value)} placeholder="Path to custom icon..." />
        </div>

        {/* Metadata (read-only) */}
        {link.id && (
          <div style={{ borderTop: '1px solid #27272a', paddingTop: 16, marginTop: 8 }}>
            <div className="text-muted text-sm" style={{ display: 'grid', gridTemplateColumns: 'auto 1fr', gap: '4px 12px' }}>
              <span>Created:</span><span>{link.created_at ? new Date(link.created_at).toLocaleString() : '—'}</span>
              <span>Updated:</span><span>{link.updated_at ? new Date(link.updated_at).toLocaleString() : '—'}</span>
              <span>Last Accessed:</span><span>{link.last_accessed_at ? new Date(link.last_accessed_at).toLocaleString() : '—'}</span>
              <span>Access Count:</span><span>{link.access_count ?? 0}</span>
              <span>Server ID:</span><span>{link.id}</span>
              <span>Local ID:</span><span>{link.local_id ?? '—'}</span>
            </div>
          </div>
        )}

        {/* Delete button */}
        {link.id && (
          <div style={{ borderTop: '1px solid #27272a', paddingTop: 16, marginTop: 16 }}>
            <button
              type="button"
              className="btn btn-danger btn-sm"
              onClick={() => { if (confirm('Delete this item and all its children?')) onDelete(link.id); }}
            >
              <Trash2 size={14} /> Delete Item
            </button>
          </div>
        )}
      </form>
    </div>
  );
}

// ── Main Page Component ──
export default function LinksPage() {
  const [treeData, setTreeData] = useState([]);
  const [selectedLink, setSelectedLink] = useState(null);
  const [expandedIds, setExpandedIds] = useState(new Set());
  const [allTags, setAllTags] = useState([]);
  const [loading, setLoading] = useState(true);
  const [search, setSearch] = useState('');
  const [searchResults, setSearchResults] = useState(null);

  const fetchTree = useCallback(async () => {
    setLoading(true);
    try {
      const [treeRes, tagsRes] = await Promise.all([linksAPI.tree(), tagsAPI.list()]);
      setTreeData(treeRes.data.links || []);
      setAllTags(tagsRes.data.tags || []);
    } catch (err) {
      console.error('Failed to load tree:', err);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { fetchTree(); }, [fetchTree]);

  // Auto-expand all folders on first load
  useEffect(() => {
    if (treeData.length > 0 && expandedIds.size === 0) {
      const ids = new Set();
      const collect = (items) => {
        for (const item of items) {
          if (item.children && item.children.length > 0) {
            ids.add(item.id);
            collect(item.children);
          }
        }
      };
      collect(treeData);
      setExpandedIds(ids);
    }
  }, [treeData]);

  const handleToggle = (id) => {
    setExpandedIds(prev => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

  const handleSelect = async (link) => {
    try {
      const res = await linksAPI.get(link.id);
      setSelectedLink(res.data.link);
    } catch {
      setSelectedLink(link);
    }
  };

  const handleSave = async () => {
    await fetchTree();
    if (selectedLink?.id) {
      try {
        const res = await linksAPI.get(selectedLink.id);
        setSelectedLink(res.data.link);
      } catch { /* may have been deleted/moved */ }
    }
  };

  const handleDelete = async (id) => {
    try {
      await linksAPI.delete(id);
      setSelectedLink(null);
      await fetchTree();
    } catch (err) {
      alert('Delete failed: ' + (err.response?.data?.error || err.message));
    }
  };

  const handleAddNew = () => {
    setSelectedLink({
      name: '', type: 0, parent_id: selectedLink?.type === 0 ? selectedLink.id : selectedLink?.parent_id || null,
      sort_order: 0, tags: [],
    });
  };

  // Search
  useEffect(() => {
    if (!search) { setSearchResults(null); return; }
    const timeout = setTimeout(async () => {
      try {
        const res = await linksAPI.search(search);
        setSearchResults(res.data.links || []);
      } catch { setSearchResults([]); }
    }, 300);
    return () => clearTimeout(timeout);
  }, [search]);

  return (
    <>
    <AppDataBanner />
    <div className="links-layout">
      {/* Left: Tree Panel */}
      <div className="tree-panel">
        <div className="tree-panel-header">
          <button className="btn btn-primary btn-sm" onClick={handleAddNew}><Plus size={14} /> Add New</button>
        </div>

        <div className="tree-search">
          <Search size={14} style={{ color: '#71717a', flexShrink: 0 }} />
          <input
            className="tree-search-input"
            placeholder="Search..."
            value={search}
            onChange={e => setSearch(e.target.value)}
          />
          {search && <button className="tree-search-clear" onClick={() => setSearch('')}><X size={12} /></button>}
        </div>

        <div className="tree-content">
          {loading ? (
            <div className="loading-page" style={{ minHeight: 200 }}><div className="spinner" /></div>
          ) : searchResults ? (
            searchResults.length === 0 ? (
              <div className="text-muted text-sm" style={{ padding: 16, textAlign: 'center' }}>No results</div>
            ) : (
              searchResults.map(link => {
                return (
                  <div
                    key={link.id}
                    className={`tree-node ${selectedLink?.id === link.id ? 'tree-node-selected' : ''}`}
                    style={{ paddingLeft: 12 }}
                    onClick={() => handleSelect(link)}
                  >
                    <TypeBadge type={link.type} size={18} />
                    <span className="tree-node-label">{link.name || 'Untitled'}</span>
                  </div>
                );
              })
            )
          ) : (
            treeData.length === 0 ? (
              <div className="text-muted text-sm" style={{ padding: 16, textAlign: 'center' }}>No links yet. Click "Add New" to create one.</div>
            ) : (
              treeData.map(link => (
                <TreeNode
                  key={link.id}
                  link={link}
                  selectedId={selectedLink?.id}
                  onSelect={handleSelect}
                  onToggle={handleToggle}
                  expandedIds={expandedIds}
                />
              ))
            )
          )}
        </div>
      </div>

      {/* Right: Edit Panel */}
      <div className="edit-panel-container">
        {selectedLink ? (
          <EditPanel
            link={selectedLink}
            allLinks={treeData}
            allTags={allTags}
            onSave={handleSave}
            onDelete={handleDelete}
            onClose={() => setSelectedLink(null)}
          />
        ) : (
          <div className="text-muted" style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', height: '100%', flexDirection: 'column', gap: 8 }}>
            <Folder size={48} style={{ color: '#3f3f46' }} />
            <p>Select an item from the tree to view or edit</p>
          </div>
        )}
      </div>
    </div>
    </>
  );
}
