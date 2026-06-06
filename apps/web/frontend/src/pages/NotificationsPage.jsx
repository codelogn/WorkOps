import { useState, useEffect } from 'react';
import { notificationsAPI } from '../api/client';
import { Bell, CheckCheck, Trash2 } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

export default function NotificationsPage() {
  const [notifications, setNotifications] = useState([]);
  const [loading, setLoading] = useState(true);

  const fetchNotifications = () => {
    setLoading(true);
    notificationsAPI.list().then(r => {
      const data = r.data;
      setNotifications(Array.isArray(data) ? data : data.notifications || []);
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetchNotifications, []);

  const handleMarkRead = async (id) => {
    try { await notificationsAPI.markRead(id); fetchNotifications(); } catch { }
  };

  const handleMarkAllRead = async () => {
    try { await notificationsAPI.markAllRead(); fetchNotifications(); } catch { }
  };

  const handleDelete = async (id) => {
    try { await notificationsAPI.delete(id); fetchNotifications(); } catch { }
  };

  const unreadCount = notifications.filter(n => !n.is_read).length;

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div>
          <h1>Notifications</h1>
          <p>{unreadCount} unread of {notifications.length} total</p>
        </div>
        {unreadCount > 0 && (
          <button className="btn btn-ghost" onClick={handleMarkAllRead}><CheckCheck size={16} /> Mark all read</button>
        )}
      </div>

      <AppDataBanner />

      <div className="card">
        {loading ? <div className="loading-page"><div className="spinner" /></div> : (
          <div className="data-list">
            {notifications.map(n => (
              <div key={n.id} className="data-item" style={{ opacity: n.is_read ? 0.6 : 1 }}>
                <div className="data-item-icon">
                  <Bell size={18} style={{ color: n.is_read ? '#52525b' : '#60a5fa' }} />
                </div>
                <div className="data-item-content">
                  <div className="data-item-title">{n.title || n.message}</div>
                  {n.message && n.title && <div className="data-item-meta">{n.message}</div>}
                  <div className="data-item-meta">
                    {n.type && <span className="badge gray" style={{ marginRight: 8 }}>{n.type}</span>}
                    {n.created_at && new Date(n.created_at).toLocaleString()}
                  </div>
                </div>
                <div className="data-item-actions">
                  {!n.is_read && (
                    <button className="btn btn-ghost btn-sm" onClick={() => handleMarkRead(n.id)} title="Mark read"><CheckCheck size={14} /></button>
                  )}
                  <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={() => handleDelete(n.id)} title="Delete"><Trash2 size={14} /></button>
                </div>
              </div>
            ))}
            {notifications.length === 0 && <p style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No notifications</p>}
          </div>
        )}
      </div>
    </>
  );
}
