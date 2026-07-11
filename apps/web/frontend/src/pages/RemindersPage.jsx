import { useState, useEffect } from 'react';
import { linksAPI } from '../api/client';
import { Clock, Bell, BellOff, Pencil, X, Plus } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

const RECURRENCE = ['None', 'Hourly', 'Daily', 'Weekly', 'Monthly', 'Yearly'];

const LINK_TYPE_LABELS = {
  0: 'Folder', 1: 'Web URL', 2: 'File', 3: 'App',
  4: 'Folder Path', 5: 'Store App', 6: 'System',
  7: 'Notes', 8: 'Terminal', 9: 'Time', 10: 'ToDo',
  11: 'WebView', 12: 'Slideshow', 13: 'Sticky Note',
  14: 'Event Auto', 15: 'Web Service', 16: 'Terminals',
  17: 'Server', 18: 'Whiteboard', 19: 'Spreadsheet',
};

function formatDate(iso) {
  if (!iso) return '—';
  const d = new Date(iso);
  return d.toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' });
}

function ReminderModal({ link, onClose, onSave }) {
  const isEdit = !!link?.id;
  const [form, setForm] = useState({
    name: link?.name || '',
    description: link?.description || '',
    start_at: link?.start_at ? link.start_at.slice(0, 16) : '',
    recurrence_kind: link?.recurrence_kind ?? 0,
    notify_before_minutes: link?.notify_before_minutes ?? 15,
    minutes_interval: link?.minutes_interval ?? 0,
    enable_reminder: link?.enable_reminder ?? true,
    notes: link?.notes || '',
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault(); setSaving(true); setError('');
    try {
      const payload = {
        ...form,
        type: 10,
        start_at: form.start_at ? new Date(form.start_at).toISOString() : null,
        recurrence_kind: Number(form.recurrence_kind),
        notify_before_minutes: Number(form.notify_before_minutes),
        minutes_interval: Number(form.minutes_interval),
      };
      if (isEdit) await linksAPI.update(link.id, payload);
      else await linksAPI.create(payload);
      onSave();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to save');
    } finally { setSaving(false); }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()} style={{ maxWidth: 480 }}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit Reminder' : 'New Reminder'}</h2>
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
            <input className="form-input" value={form.description} onChange={e => setForm({ ...form, description: e.target.value })} />
          </div>
          <div className="form-group">
            <label className="form-label">Start At</label>
            <input className="form-input" type="datetime-local" value={form.start_at} onChange={e => setForm({ ...form, start_at: e.target.value })} />
          </div>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <div className="form-group">
              <label className="form-label">Recurrence</label>
              <select className="form-input" value={form.recurrence_kind} onChange={e => setForm({ ...form, recurrence_kind: Number(e.target.value) })}>
                {RECURRENCE.map((r, i) => <option key={i} value={i}>{r}</option>)}
              </select>
            </div>
            <div className="form-group">
              <label className="form-label">Notify Before (min)</label>
              <input className="form-input" type="number" min="0" value={form.notify_before_minutes} onChange={e => setForm({ ...form, notify_before_minutes: e.target.value })} />
            </div>
          </div>
          {form.recurrence_kind === 1 && (
            <div className="form-group">
              <label className="form-label">Interval (minutes)</label>
              <input className="form-input" type="number" min="1" value={form.minutes_interval} onChange={e => setForm({ ...form, minutes_interval: e.target.value })} />
            </div>
          )}
          <div className="form-group">
            <label className="form-label">Notes</label>
            <textarea className="form-input" rows={3} value={form.notes} onChange={e => setForm({ ...form, notes: e.target.value })} style={{ resize: 'vertical' }} />
          </div>
          <div className="form-group" style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <input type="checkbox" id="rem-enabled" checked={form.enable_reminder} onChange={e => setForm({ ...form, enable_reminder: e.target.checked })} />
            <label htmlFor="rem-enabled" className="form-label" style={{ margin: 0 }}>Reminder enabled</label>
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

export default function RemindersPage() {
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [modal, setModal] = useState(null);

  const fetch = () => {
    setLoading(true);
    linksAPI.list({ has_reminder: true }).then(r => {
      const data = r.data;
      setItems(Array.isArray(data) ? data : data.links || []);
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetch, []);

  const toggleReminder = async (link) => {
    try {
      await linksAPI.update(link.id, { enable_reminder: !link.enable_reminder });
      fetch();
    } catch { alert('Update failed'); }
  };

  const handleDelete = async (id) => {
    if (!confirm('Delete this reminder?')) return;
    try { await linksAPI.delete(id); fetch(); } catch { alert('Delete failed'); }
  };

  const enabled = items.filter(i => i.enable_reminder);
  const disabled = items.filter(i => !i.enable_reminder);

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div>
          <h1>Reminders</h1>
          <p>{enabled.length} active · {disabled.length} disabled</p>
        </div>
        <button className="btn btn-primary" onClick={() => setModal('new')}>
          <Plus size={16} /> New Reminder
        </button>
      </div>

      <AppDataBanner />

      <div className="card">
        {loading ? (
          <div className="loading-page"><div className="spinner" /></div>
        ) : items.length === 0 ? (
          <p style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No reminders yet</p>
        ) : (
          <div className="data-list">
            {items.map(item => (
              <div key={item.id} className="data-item">
                <div className="data-item-icon">
                  <Clock size={18} style={{ color: item.enable_reminder ? '#3b82f6' : '#52525b' }} />
                </div>
                <div className="data-item-content">
                  <div className="data-item-title">{item.name}</div>
                  <div className="data-item-meta" style={{ display: 'flex', gap: 12, flexWrap: 'wrap' }}>
                    <span>Start: {formatDate(item.start_at)}</span>
                    <span>Recurrence: {RECURRENCE[item.recurrence_kind] || 'None'}</span>
                    {item.notify_before_minutes > 0 && (
                      <span>Notify {item.notify_before_minutes}m before</span>
                    )}
                    {item.type !== 9 && item.type !== 10 && (
                      <span className="badge gray">{LINK_TYPE_LABELS[item.type] || `Type ${item.type}`}</span>
                    )}
                  </div>
                  {item.description && (
                    <div className="data-item-meta" style={{ marginTop: 2 }}>{item.description}</div>
                  )}
                </div>
                <div style={{ flexShrink: 0 }}>
                  {item.enable_reminder
                    ? <span className="badge blue">Active</span>
                    : <span className="badge gray">Off</span>}
                </div>
                <div className="data-item-actions">
                  <button
                    className="btn btn-ghost btn-sm"
                    title={item.enable_reminder ? 'Disable reminder' : 'Enable reminder'}
                    onClick={() => toggleReminder(item)}
                  >
                    {item.enable_reminder ? <BellOff size={14} /> : <Bell size={14} />}
                  </button>
                  <button className="btn btn-ghost btn-sm" onClick={() => setModal(item)}>
                    <Pencil size={14} />
                  </button>
                  <button
                    className="btn btn-ghost btn-sm"
                    style={{ color: '#ef4444' }}
                    onClick={() => handleDelete(item.id)}
                  >
                    <X size={14} />
                  </button>
                </div>
              </div>
            ))}
          </div>
        )}
      </div>

      {modal && (
        <ReminderModal
          link={modal === 'new' ? {} : modal}
          onClose={() => setModal(null)}
          onSave={() => { setModal(null); fetch(); }}
        />
      )}
    </>
  );
}
