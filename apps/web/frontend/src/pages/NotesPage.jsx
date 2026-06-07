import { useState, useEffect } from 'react';
import { linksAPI } from '../api/client';
import { StickyNote, CheckSquare, Plus, Pencil, Trash2, X, Square, CheckCheck } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

const LINK_TYPE_NOTES = 7;
const LINK_TYPE_TODO = 10;

function NoteModal({ note, onClose, onSave }) {
  const isEdit = !!note?.id;
  const isTodo = note?._tab === 'todo';
  const [form, setForm] = useState({
    name: note?.name || '',
    notes: note?.notes || '',
    description: note?.description || '',
    status: note?.status || '',
  });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (e) => {
    e.preventDefault(); setSaving(true); setError('');
    try {
      const payload = { ...form, type: isTodo ? LINK_TYPE_TODO : LINK_TYPE_NOTES };
      if (isEdit) await linksAPI.update(note.id, payload);
      else await linksAPI.create(payload);
      onSave();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to save');
    } finally { setSaving(false); }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()} style={{ maxWidth: 500 }}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>
            {isEdit ? `Edit ${isTodo ? 'Task' : 'Note'}` : `New ${isTodo ? 'Task' : 'Note'}`}
          </h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div className="form-group">
            <label className="form-label">{isTodo ? 'Task name' : 'Title'}</label>
            <input className="form-input" value={form.name} onChange={e => setForm({ ...form, name: e.target.value })} required />
          </div>
          {!isTodo && (
            <div className="form-group">
              <label className="form-label">Content</label>
              <textarea className="form-input" rows={8} value={form.notes}
                onChange={e => setForm({ ...form, notes: e.target.value })}
                style={{ resize: 'vertical', fontFamily: 'monospace', fontSize: 13 }} />
            </div>
          )}
          <div className="form-group">
            <label className="form-label">Description</label>
            <input className="form-input" value={form.description} onChange={e => setForm({ ...form, description: e.target.value })} />
          </div>
          {isTodo && (
            <div className="form-group">
              <label className="form-label">Status</label>
              <select className="form-input" value={form.status} onChange={e => setForm({ ...form, status: e.target.value })}>
                <option value="">Pending</option>
                <option value="done">Done</option>
                <option value="in-progress">In Progress</option>
                <option value="cancelled">Cancelled</option>
              </select>
            </div>
          )}
          <div className="modal-actions">
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="submit" className="btn btn-primary" disabled={saving}>{saving ? 'Saving…' : 'Save'}</button>
          </div>
        </form>
      </div>
    </div>
  );
}

function NotesList({ notes, onEdit, onDelete }) {
  if (notes.length === 0)
    return <p style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No notes yet</p>;

  return (
    <div className="data-list">
      {notes.map(note => (
        <div key={note.id} className="data-item" style={{ alignItems: 'flex-start' }}>
          <div className="data-item-icon" style={{ marginTop: 2 }}>
            <StickyNote size={18} style={{ color: '#fbbf24' }} />
          </div>
          <div className="data-item-content">
            <div className="data-item-title">{note.name}</div>
            {note.notes && (
              <div className="data-item-meta" style={{
                whiteSpace: 'pre-wrap', marginTop: 4,
                maxHeight: 80, overflow: 'hidden',
                fontSize: 12, lineHeight: 1.5,
              }}>
                {note.notes}
              </div>
            )}
            {note.description && (
              <div className="data-item-meta">{note.description}</div>
            )}
          </div>
          <div className="data-item-actions">
            <button className="btn btn-ghost btn-sm" onClick={() => onEdit(note)}><Pencil size={14} /></button>
            <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => onDelete(note.id)}><Trash2 size={14} /></button>
          </div>
        </div>
      ))}
    </div>
  );
}

function TodoList({ todos, onToggle, onEdit, onDelete }) {
  if (todos.length === 0)
    return <p style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No tasks yet</p>;

  return (
    <div className="data-list">
      {todos.map(todo => {
        const done = todo.status === 'done';
        return (
          <div key={todo.id} className="data-item">
            <button
              className="btn btn-ghost btn-sm"
              style={{ padding: '4px 2px', flexShrink: 0 }}
              title={done ? 'Mark pending' : 'Mark done'}
              onClick={() => onToggle(todo)}
            >
              {done ? <CheckCheck size={18} style={{ color: '#22c55e' }} /> : <Square size={18} style={{ color: '#71717a' }} />}
            </button>
            <div className="data-item-content">
              <div className="data-item-title" style={{ textDecoration: done ? 'line-through' : 'none', color: done ? '#71717a' : undefined }}>
                {todo.name}
              </div>
              {todo.description && <div className="data-item-meta">{todo.description}</div>}
            </div>
            {todo.status && todo.status !== 'done' && (
              <span className="badge gray" style={{ textTransform: 'capitalize', flexShrink: 0 }}>{todo.status}</span>
            )}
            <div className="data-item-actions">
              <button className="btn btn-ghost btn-sm" onClick={() => onEdit(todo)}><Pencil size={14} /></button>
              <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => onDelete(todo.id)}><Trash2 size={14} /></button>
            </div>
          </div>
        );
      })}
    </div>
  );
}

export default function NotesPage() {
  const [notes, setNotes] = useState([]);
  const [todos, setTodos] = useState([]);
  const [loading, setLoading] = useState(true);
  const [tab, setTab] = useState('notes');
  const [modal, setModal] = useState(null);

  const fetchAll = () => {
    setLoading(true);
    Promise.all([
      linksAPI.list({ link_type: LINK_TYPE_NOTES }),
      linksAPI.list({ link_type: LINK_TYPE_TODO }),
    ]).then(([notesRes, todosRes]) => {
      const n = notesRes.data; const t = todosRes.data;
      setNotes(Array.isArray(n) ? n : n.links || []);
      setTodos(Array.isArray(t) ? t : t.links || []);
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetchAll, []);

  const handleDelete = async (id) => {
    if (!confirm('Delete this item?')) return;
    try { await linksAPI.delete(id); fetchAll(); } catch { alert('Delete failed'); }
  };

  const toggleTodo = async (todo) => {
    try {
      await linksAPI.update(todo.id, { status: todo.status === 'done' ? '' : 'done' });
      fetchAll();
    } catch { alert('Update failed'); }
  };

  const openModal = (item = null) => {
    if (item) setModal({ ...item, _tab: tab });
    else setModal({ _tab: tab });
  };

  const pending = todos.filter(t => t.status !== 'done');
  const done = todos.filter(t => t.status === 'done');

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div>
          <h1>Notes &amp; Tasks</h1>
          <p>{notes.length} notes · {pending.length} pending / {done.length} done tasks</p>
        </div>
        <button className="btn btn-primary" onClick={() => openModal()}>
          <Plus size={16} /> {tab === 'notes' ? 'New Note' : 'New Task'}
        </button>
      </div>

      <AppDataBanner />

      {/* Tabs */}
      <div style={{ display: 'flex', gap: 4, marginBottom: 16 }}>
        <button
          className={`btn ${tab === 'notes' ? 'btn-primary' : 'btn-ghost'}`}
          onClick={() => setTab('notes')}
          style={{ display: 'flex', alignItems: 'center', gap: 6 }}
        >
          <StickyNote size={14} /> Notes ({notes.length})
        </button>
        <button
          className={`btn ${tab === 'todos' ? 'btn-primary' : 'btn-ghost'}`}
          onClick={() => setTab('todos')}
          style={{ display: 'flex', alignItems: 'center', gap: 6 }}
        >
          <CheckSquare size={14} /> Tasks ({todos.length})
        </button>
      </div>

      <div className="card">
        {loading ? (
          <div className="loading-page"><div className="spinner" /></div>
        ) : tab === 'notes' ? (
          <NotesList
            notes={notes}
            onEdit={n => openModal(n)}
            onDelete={handleDelete}
          />
        ) : (
          <TodoList
            todos={todos}
            onToggle={toggleTodo}
            onEdit={t => openModal(t)}
            onDelete={handleDelete}
          />
        )}
      </div>

      {modal && (
        <NoteModal
          note={modal}
          onClose={() => setModal(null)}
          onSave={() => { setModal(null); fetchAll(); }}
        />
      )}
    </>
  );
}
