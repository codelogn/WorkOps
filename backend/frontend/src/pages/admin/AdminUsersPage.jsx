import { useState, useEffect } from 'react';
import { adminAPI } from '../../api/client';
import { Plus, Pencil, Trash2, X } from 'lucide-react';

function UserModal({ user, onClose, onSave }) {
  const isEdit = !!user?.id;
  const [form, setForm] = useState({
    username: user?.username || '',
    email: user?.email || '',
    password: '',
    is_admin: user?.is_admin || false,
    is_active: user?.is_active ?? true,
  });
  const [error, setError] = useState('');
  const [saving, setSaving] = useState(false);

  const handleSubmit = async (e) => {
    e.preventDefault();
    setSaving(true); setError('');
    try {
      const payload = { ...form };
      if (isEdit && !payload.password) delete payload.password;
      if (isEdit) await adminAPI.updateUser(user.id, payload);
      else await adminAPI.createUser(payload);
      onSave();
    } catch (err) {
      setError(err.response?.data?.error || 'Failed to save user');
    } finally { setSaving(false); }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>{isEdit ? 'Edit User' : 'Create User'}</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        {error && <div className="login-error">{error}</div>}
        <form onSubmit={handleSubmit}>
          <div className="form-group">
            <label className="form-label">Username</label>
            <input className="form-input" value={form.username} onChange={e => setForm({ ...form, username: e.target.value })} required />
          </div>
          <div className="form-group">
            <label className="form-label">Email</label>
            <input className="form-input" type="email" value={form.email} onChange={e => setForm({ ...form, email: e.target.value })} />
          </div>
          <div className="form-group">
            <label className="form-label">{isEdit ? 'New Password (leave blank to keep)' : 'Password'}</label>
            <input className="form-input" type="password" value={form.password}
              onChange={e => setForm({ ...form, password: e.target.value })} {...(!isEdit && { required: true })} />
          </div>
          <div className="form-group">
            <label className="form-checkbox"><input type="checkbox" checked={form.is_admin}
              onChange={e => setForm({ ...form, is_admin: e.target.checked })} /> Administrator</label>
          </div>
          <div className="form-group">
            <label className="form-checkbox"><input type="checkbox" checked={form.is_active}
              onChange={e => setForm({ ...form, is_active: e.target.checked })} /> Active</label>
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

export default function AdminUsersPage() {
  const [users, setUsers] = useState([]);
  const [loading, setLoading] = useState(true);
  const [modal, setModal] = useState(null); // null | 'new' | user object
  const [deleteConfirm, setDeleteConfirm] = useState(null);

  const fetchUsers = () => {
    setLoading(true);
    adminAPI.listUsers().then(r => setUsers(r.data.users || r.data)).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetchUsers, []);

  const handleDelete = async (id) => {
    try {
      await adminAPI.deleteUser(id);
      setDeleteConfirm(null);
      fetchUsers();
    } catch (err) { alert(err.response?.data?.error || 'Delete failed'); }
  };

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>User Management</h1><p>Manage user accounts</p></div>
        <button className="btn btn-primary" onClick={() => setModal('new')}><Plus size={16} /> Add User</button>
      </div>

      {loading ? (
        <div className="loading-page"><div className="spinner" /></div>
      ) : (
        <div className="card">
          <div className="table-wrap">
            <table>
              <thead>
                <tr><th>ID</th><th>Username</th><th>Email</th><th>Role</th><th>Status</th><th>Created</th><th>Actions</th></tr>
              </thead>
              <tbody>
                {users.map(u => (
                  <tr key={u.id}>
                    <td>{u.id}</td>
                    <td style={{ fontWeight: 500 }}>{u.username}</td>
                    <td>{u.email || '—'}</td>
                    <td><span className={`badge ${u.is_admin ? 'amber' : 'blue'}`}>{u.is_admin ? 'Admin' : 'User'}</span></td>
                    <td><span className={`badge ${u.is_active !== false ? 'green' : 'red'}`}>{u.is_active !== false ? 'Active' : 'Inactive'}</span></td>
                    <td className="text-sm text-muted">{u.created_at ? new Date(u.created_at).toLocaleDateString() : '—'}</td>
                    <td>
                      <div className="flex gap-2">
                        <button className="btn btn-ghost btn-sm" onClick={() => setModal(u)}><Pencil size={14} /></button>
                        <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => setDeleteConfirm(u)}><Trash2 size={14} /></button>
                      </div>
                    </td>
                  </tr>
                ))}
                {users.length === 0 && <tr><td colSpan={7} style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No users found</td></tr>}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {modal && (
        <UserModal user={modal === 'new' ? {} : modal} onClose={() => setModal(null)}
          onSave={() => { setModal(null); fetchUsers(); }} />
      )}

      {deleteConfirm && (
        <div className="modal-overlay" onClick={() => setDeleteConfirm(null)}>
          <div className="modal" onClick={e => e.stopPropagation()} style={{ maxWidth: 400 }}>
            <h2 className="modal-title">Delete User</h2>
            <p>Are you sure you want to delete <strong>{deleteConfirm.username}</strong>? This action cannot be undone.</p>
            <div className="modal-actions">
              <button className="btn btn-ghost" onClick={() => setDeleteConfirm(null)}>Cancel</button>
              <button className="btn btn-danger" onClick={() => handleDelete(deleteConfirm.id)}>Delete</button>
            </div>
          </div>
        </div>
      )}
    </>
  );
}
