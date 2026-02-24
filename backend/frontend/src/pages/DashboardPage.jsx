import { useState, useEffect } from 'react';
import { linksAPI, tagsAPI, appsAPI, notificationsAPI } from '../api/client';
import { useAuth } from '../contexts/AuthContext';
import { Link2, Tags, AppWindow, Bell, TrendingUp } from 'lucide-react';

export default function DashboardPage() {
  const { user } = useAuth();
  const [stats, setStats] = useState({ links: 0, tags: 0, apps: 0, notifications: 0 });
  const [recentLinks, setRecentLinks] = useState([]);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    Promise.all([
      linksAPI.list({ per_page: 5 }).catch(() => ({ data: { links: [], total: 0 } })),
      tagsAPI.list().catch(() => ({ data: [] })),
      appsAPI.list().catch(() => ({ data: [] })),
      notificationsAPI.unreadCount().catch(() => ({ data: { count: 0 } })),
    ]).then(([linksRes, tagsRes, appsRes, notifRes]) => {
      const linksData = linksRes.data;
      const links = linksData.links || linksData;
      setStats({
        links: linksData.total || (Array.isArray(links) ? links.length : 0),
        tags: Array.isArray(tagsRes.data) ? tagsRes.data.length : (tagsRes.data.tags?.length || 0),
        apps: Array.isArray(appsRes.data) ? appsRes.data.length : (appsRes.data.apps?.length || 0),
        notifications: notifRes.data.count || notifRes.data.unread_count || 0,
      });
      setRecentLinks(Array.isArray(links) ? links.slice(0, 5) : []);
    }).finally(() => setLoading(false));
  }, []);

  if (loading) return <div className="loading-page"><div className="spinner" /><span>Loading...</span></div>;

  return (
    <>
      <div className="page-header">
        <h1>Welcome, {user?.username}!</h1>
        <p>Here's your WinWork overview</p>
      </div>

      <div className="stat-grid">
        <div className="stat-card blue"><div className="stat-label"><Link2 size={14} style={{ display: 'inline', marginRight: 4 }} />Links</div><div className="stat-value">{stats.links}</div></div>
        <div className="stat-card green"><div className="stat-label"><Tags size={14} style={{ display: 'inline', marginRight: 4 }} />Tags</div><div className="stat-value">{stats.tags}</div></div>
        <div className="stat-card amber"><div className="stat-label"><AppWindow size={14} style={{ display: 'inline', marginRight: 4 }} />Apps</div><div className="stat-value">{stats.apps}</div></div>
        <div className="stat-card purple"><div className="stat-label"><Bell size={14} style={{ display: 'inline', marginRight: 4 }} />Unread Notifications</div><div className="stat-value">{stats.notifications}</div></div>
      </div>

      <div className="card">
        <div className="card-header"><span className="card-title">Recent Links</span></div>
        {recentLinks.length === 0 ? (
          <p className="text-muted" style={{ padding: 20, textAlign: 'center' }}>No links yet. Add your first link!</p>
        ) : (
          <div className="data-list">
            {recentLinks.map(link => (
              <div key={link.id} className="data-item">
                <div className="data-item-icon">🔗</div>
                <div className="data-item-content">
                  <div className="data-item-title">{link.title || link.url}</div>
                  <div className="data-item-meta">
                    {link.url && <a href={link.url} target="_blank" rel="noopener noreferrer">{link.url}</a>}
                  </div>
                </div>
                {link.tags && link.tags.length > 0 && (
                  <div className="flex gap-2">
                    {link.tags.slice(0, 3).map(t => (
                      <span key={t.id || t} className="badge blue">{t.name || t}</span>
                    ))}
                  </div>
                )}
              </div>
            ))}
          </div>
        )}
      </div>
    </>
  );
}
