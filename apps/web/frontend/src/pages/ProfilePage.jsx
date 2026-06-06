import { useState } from 'react';
import { useAuth } from '../contexts/AuthContext';
import { authAPI } from '../api/client';
import { User, Shield, Clock } from 'lucide-react';

export default function ProfilePage() {
  const { user, fetchUser } = useAuth();
  const [currentPw, setCurrentPw] = useState('');
  const [newPw, setNewPw] = useState('');
  const [confirmPw, setConfirmPw] = useState('');
  const [msg, setMsg] = useState({ type: '', text: '' });
  const [loading, setLoading] = useState(false);

  const handlePassword = async (e) => {
    e.preventDefault();
    if (newPw !== confirmPw) { setMsg({ type: 'error', text: 'Passwords do not match' }); return; }
    if (newPw.length < 6) { setMsg({ type: 'error', text: 'Password must be at least 6 characters' }); return; }
    setLoading(true);
    try {
      await authAPI.changePassword({ current_password: currentPw, new_password: newPw });
      setMsg({ type: 'success', text: 'Password changed successfully' });
      setCurrentPw(''); setNewPw(''); setConfirmPw('');
    } catch (err) {
      setMsg({ type: 'error', text: err.response?.data?.error || 'Failed to change password' });
    } finally {
      setLoading(false);
    }
  };

  return (
    <>
      <div className="page-header">
        <h1>Profile</h1>
        <p>Manage your account settings</p>
      </div>

      <div className="grid-2">
        <div className="card">
          <div className="card-header"><span className="card-title">Account Info</span></div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <div className="flex items-center gap-2">
              <User size={18} style={{ color: '#60a5fa' }} />
              <div><div className="text-muted text-sm">Username</div><div>{user?.username}</div></div>
            </div>
            <div className="flex items-center gap-2">
              <Shield size={18} style={{ color: user?.is_admin ? '#f59e0b' : '#22c55e' }} />
              <div><div className="text-muted text-sm">Role</div><div>{user?.is_admin ? 'Administrator' : 'User'}</div></div>
            </div>
            <div className="flex items-center gap-2">
              <Clock size={18} style={{ color: '#a1a1aa' }} />
              <div><div className="text-muted text-sm">User ID</div><div>{user?.id}</div></div>
            </div>
          </div>
        </div>

        <div className="card">
          <div className="card-header"><span className="card-title">Change Password</span></div>
          {msg.text && (
            <div style={{
              padding: '10px 14px', borderRadius: 8, marginBottom: 16, fontSize: '0.85rem',
              background: msg.type === 'error' ? '#450a0a' : '#052e16',
              border: `1px solid ${msg.type === 'error' ? '#7f1d1d' : '#166534'}`,
              color: msg.type === 'error' ? '#f87171' : '#4ade80',
            }}>{msg.text}</div>
          )}
          <form onSubmit={handlePassword}>
            <div className="form-group">
              <label className="form-label">Current Password</label>
              <input className="form-input" type="password" value={currentPw}
                onChange={(e) => setCurrentPw(e.target.value)} required />
            </div>
            <div className="form-group">
              <label className="form-label">New Password</label>
              <input className="form-input" type="password" value={newPw}
                onChange={(e) => setNewPw(e.target.value)} required />
            </div>
            <div className="form-group">
              <label className="form-label">Confirm New Password</label>
              <input className="form-input" type="password" value={confirmPw}
                onChange={(e) => setConfirmPw(e.target.value)} required />
            </div>
            <button className="btn btn-primary" type="submit" disabled={loading}>
              {loading ? 'Saving...' : 'Update Password'}
            </button>
          </form>
        </div>
      </div>
    </>
  );
}
