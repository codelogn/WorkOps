import { useState, useEffect } from 'react';
import { linksAPI, tagsAPI, appsAPI, notificationsAPI, syncAPI } from '../api/client';
import { useAuth } from '../contexts/AuthContext';
import { Link2, Tags, AppWindow, Bell, RefreshCw, Database, Lock, AlertTriangle, Clock, Activity, CheckCircle, Upload, Download, Trash2, XCircle, FileWarning } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

function formatDate(iso) {
  if (!iso) return '—';
  const d = new Date(iso);
  return d.toLocaleString(undefined, { month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit', second: '2-digit' });
}

function actionBadge(action) {
  const map = { create: 'green', update: 'blue', delete: 'red' };
  return <span className={`badge ${map[action] || 'gray'}`}>{action}</span>;
}

function actionIcon(action) {
  if (action === 'create') return <Upload size={13} />;
  if (action === 'update') return <Download size={13} />;
  if (action === 'delete') return <Trash2 size={13} />;
  return <Activity size={13} />;
}

export default function DashboardPage() {
  const { user } = useAuth();
  const [stats, setStats] = useState({ links: 0, tags: 0, apps: 0, notifications: 0 });
  const [recentLinks, setRecentLinks] = useState([]);
  const [loading, setLoading] = useState(true);

  // Sync state
  const [syncStatus, setSyncStatus] = useState(null);
  const [syncActivity, setSyncActivity] = useState(null);
  const [syncLoading, setSyncLoading] = useState(true);
  const [syncError, setSyncError] = useState(null);
  const [activeTab, setActiveTab] = useState('activity');
  const [errorLogs, setErrorLogs] = useState([]);
  const [errorLogsLoading, setErrorLogsLoading] = useState(false);
  const [clearingLogs, setClearingLogs] = useState(false);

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

  const fetchSyncData = () => {
    setSyncLoading(true);
    setSyncError(null);
    Promise.all([
      syncAPI.status().catch(e => ({ data: null, error: e })),
      syncAPI.activity({ limit: 30 }).catch(e => ({ data: null, error: e })),
      syncAPI.errorLogs({ limit: 50 }).catch(e => ({ data: null, error: e })),
    ]).then(([statusRes, activityRes, errorLogsRes]) => {
      if (statusRes.data) setSyncStatus(statusRes.data);
      if (activityRes.data) setSyncActivity(activityRes.data);
      if (errorLogsRes.data) setErrorLogs(errorLogsRes.data.logs || []);
      if (!statusRes.data && !activityRes.data) {
        setSyncError('Unable to fetch sync data. Server may be unreachable.');
      }
    }).finally(() => setSyncLoading(false));
  };

  const handleClearLogs = async () => {
    setClearingLogs(true);
    try {
      await syncAPI.clearErrorLogs();
      setErrorLogs([]);
    } catch { /* ignore */ }
    finally { setClearingLogs(false); }
  };

  useEffect(() => { fetchSyncData(); }, []);

  if (loading) return <div className="loading-page"><div className="spinner" /><span>Loading...</span></div>;

  const summary = syncActivity?.summary;
  const entries = syncActivity?.entries || [];
  const activeLock = syncActivity?.active_lock;
  const entityStatus = syncStatus?.sync_status || {};

  return (
    <>
      <div className="page-header">
        <h1>Welcome, {user?.username}!</h1>
        <p>Here's your WinWork overview</p>
      </div>

      <AppDataBanner text="Showing data synced from the WinWork desktop application" />

      {/* Content Stats */}
      <div className="stat-grid">
        <div className="stat-card blue"><div className="stat-label"><Link2 size={14} style={{ display: 'inline', marginRight: 4 }} />Links</div><div className="stat-value">{stats.links}</div></div>
        <div className="stat-card green"><div className="stat-label"><Tags size={14} style={{ display: 'inline', marginRight: 4 }} />Tags</div><div className="stat-value">{stats.tags}</div></div>
        <div className="stat-card amber"><div className="stat-label"><AppWindow size={14} style={{ display: 'inline', marginRight: 4 }} />Apps</div><div className="stat-value">{stats.apps}</div></div>
        <div className="stat-card purple"><div className="stat-label"><Bell size={14} style={{ display: 'inline', marginRight: 4 }} />Unread Notifications</div><div className="stat-value">{stats.notifications}</div></div>
      </div>

      {/* Recent Links */}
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

      {/* ── Sync & Import Status ── */}
      <div style={{ marginTop: 24 }}>
        <div className="page-header" style={{ marginBottom: 16, display: 'flex', alignItems: 'center', gap: 12 }}>
          <h2 style={{ margin: 0 }}>Sync &amp; Import Status</h2>
          <button
            className="btn btn-secondary btn-sm"
            onClick={fetchSyncData}
            disabled={syncLoading}
            style={{ display: 'inline-flex', alignItems: 'center', gap: 4, padding: '4px 10px', fontSize: 12 }}
          >
            <RefreshCw size={13} className={syncLoading ? 'spinning' : ''} /> Refresh
          </button>
        </div>

        {syncError && (
          <div className="card" style={{ borderColor: '#f59e0b', marginBottom: 16 }}>
            <div style={{ padding: 16, display: 'flex', alignItems: 'center', gap: 8, color: '#f59e0b' }}>
              <AlertTriangle size={16} /> {syncError}
            </div>
          </div>
        )}

        {syncLoading && !syncActivity ? (
          <div className="card" style={{ padding: 32, textAlign: 'center' }}>
            <div className="spinner" style={{ margin: '0 auto 8px' }} /><span className="text-muted">Loading sync data...</span>
          </div>
        ) : (
          <>
            {/* Summary stat cards */}
            <div className="stat-grid">
              <div className="stat-card blue">
                <div className="stat-label"><Database size={14} style={{ display: 'inline', marginRight: 4 }} />Total Sync Entries</div>
                <div className="stat-value">{summary?.total_entries ?? '—'}</div>
              </div>
              <div className="stat-card green">
                <div className="stat-label"><CheckCircle size={14} style={{ display: 'inline', marginRight: 4 }} />Clients</div>
                <div className="stat-value">{summary?.distinct_clients ?? '—'}</div>
              </div>
              <div className="stat-card amber">
                <div className="stat-label"><Clock size={14} style={{ display: 'inline', marginRight: 4 }} />Last Sync</div>
                <div className="stat-value" style={{ fontSize: 16 }}>{summary?.last_sync_at ? formatDate(summary.last_sync_at) : 'Never'}</div>
              </div>
              <div className="stat-card red">
                <div className="stat-label"><AlertTriangle size={14} style={{ display: 'inline', marginRight: 4 }} />Unresolved Conflicts</div>
                <div className="stat-value">{summary?.unresolved_conflicts ?? '—'}</div>
              </div>
            </div>

            {/* Active Lock Banner */}
            {activeLock && (
              <div className="card" style={{ marginBottom: 16, borderColor: '#f59e0b' }}>
                <div style={{ padding: '12px 16px', display: 'flex', alignItems: 'center', gap: 10 }}>
                  <Lock size={16} style={{ color: '#f59e0b' }} />
                  <div>
                    <strong style={{ color: '#fbbf24' }}>Sync Lock Active</strong>
                    <span className="text-muted" style={{ marginLeft: 12 }}>
                      Client: <code>{activeLock.client_id}</code> &middot; Entity: <span className="badge amber">{activeLock.entity_type || 'all'}</span> &middot; Expires: {formatDate(activeLock.expires_at)}
                    </span>
                  </div>
                </div>
              </div>
            )}

            {/* Tab Navigation */}
            <div className="tabs" style={{ marginBottom: 0 }}>
              <button className={`tab ${activeTab === 'activity' ? 'active' : ''}`} onClick={() => setActiveTab('activity')}>
                <Activity size={14} style={{ marginRight: 4 }} /> Recent Activity
              </button>
              <button className={`tab ${activeTab === 'entities' ? 'active' : ''}`} onClick={() => setActiveTab('entities')}>
                <Database size={14} style={{ marginRight: 4 }} /> Entity Status
              </button>
              <button className={`tab ${activeTab === 'breakdown' ? 'active' : ''}`} onClick={() => setActiveTab('breakdown')}>
                <RefreshCw size={14} style={{ marginRight: 4 }} /> Action Breakdown
              </button>
              <button className={`tab ${activeTab === 'errors' ? 'active' : ''}`} onClick={() => setActiveTab('errors')}>
                <FileWarning size={14} style={{ marginRight: 4 }} /> Error Logs
                {errorLogs.length > 0 && <span className="badge red" style={{ marginLeft: 6, fontSize: 10 }}>{errorLogs.length}</span>}
              </button>
            </div>

            {/* Recent Activity Tab */}
            {activeTab === 'activity' && (
              <div className="card" style={{ borderTopLeftRadius: 0, borderTopRightRadius: 0 }}>
                {entries.length === 0 ? (
                  <p className="text-muted" style={{ padding: 24, textAlign: 'center' }}>No sync activity yet. Import or sync data from your WinWork desktop app.</p>
                ) : (
                  <div className="table-wrap">
                    <table>
                      <thead>
                        <tr>
                          <th>Time</th>
                          <th>Entity Type</th>
                          <th>Action</th>
                          <th>Entity ID</th>
                          <th>Client</th>
                          <th>Version</th>
                          <th>Status</th>
                        </tr>
                      </thead>
                      <tbody>
                        {entries.map(e => (
                          <tr key={e.id}>
                            <td style={{ whiteSpace: 'nowrap' }}>{formatDate(e.changed_at)}</td>
                            <td><span className="badge blue">{e.entity_type}</span></td>
                            <td>{actionBadge(e.action)}</td>
                            <td className="text-muted" style={{ fontFamily: 'monospace', fontSize: 12 }}>{e.entity_id || e.local_id || '—'}</td>
                            <td className="text-muted" style={{ fontFamily: 'monospace', fontSize: 11, maxWidth: 120, overflow: 'hidden', textOverflow: 'ellipsis' }}>{e.client_id || '—'}</td>
                            <td>{e.sync_version ?? '—'}</td>
                            <td>
                              {e.conflict_data && !e.conflict_resolved
                                ? <span className="badge red">conflict</span>
                                : e.synced_at
                                  ? <span className="badge green">synced</span>
                                  : <span className="badge gray">pending</span>}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </div>
            )}

            {/* Entity Status Tab */}
            {activeTab === 'entities' && (
              <div className="card" style={{ borderTopLeftRadius: 0, borderTopRightRadius: 0 }}>
                {Object.keys(entityStatus).length === 0 ? (
                  <p className="text-muted" style={{ padding: 24, textAlign: 'center' }}>No entity sync data available.</p>
                ) : (
                  <div className="table-wrap">
                    <table>
                      <thead>
                        <tr>
                          <th>Entity Type</th>
                          <th>Max Sync Version</th>
                          <th>Total Records</th>
                        </tr>
                      </thead>
                      <tbody>
                        {Object.entries(entityStatus)
                          .sort(([, a], [, b]) => (b.total_sync_records || 0) - (a.total_sync_records || 0))
                          .map(([type, info]) => (
                          <tr key={type}>
                            <td><span className="badge blue">{type}</span></td>
                            <td>{info.max_sync_version ?? '—'}</td>
                            <td>{info.total_sync_records ?? 0}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </div>
            )}

            {/* Action Breakdown Tab */}
            {activeTab === 'breakdown' && (
              <div className="card" style={{ borderTopLeftRadius: 0, borderTopRightRadius: 0 }}>
                <div style={{ padding: 20 }}>
                  <div className="grid-2">
                    {/* By Action */}
                    <div>
                      <h4 style={{ margin: '0 0 12px', fontSize: 14, color: '#a1a1aa' }}>By Action</h4>
                      {summary?.by_action && Object.keys(summary.by_action).length > 0 ? (
                        <div className="data-list">
                          {Object.entries(summary.by_action).sort(([,a],[,b]) => b - a).map(([action, count]) => (
                            <div key={action} className="data-item" style={{ padding: '8px 0' }}>
                              <div className="data-item-icon" style={{ width: 28 }}>{actionIcon(action)}</div>
                              <div className="data-item-content">
                                <div className="data-item-title" style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                                  {actionBadge(action)} <span className="text-muted">×{count}</span>
                                </div>
                              </div>
                              <div style={{ fontWeight: 600, fontSize: 18, color: '#e4e4e7' }}>{count}</div>
                            </div>
                          ))}
                        </div>
                      ) : <p className="text-muted">No actions recorded.</p>}
                    </div>
                    {/* By Entity Type */}
                    <div>
                      <h4 style={{ margin: '0 0 12px', fontSize: 14, color: '#a1a1aa' }}>By Entity Type</h4>
                      {summary?.by_entity_type && Object.keys(summary.by_entity_type).length > 0 ? (
                        <div className="data-list">
                          {Object.entries(summary.by_entity_type).sort(([,a],[,b]) => b - a).map(([type, count]) => (
                            <div key={type} className="data-item" style={{ padding: '8px 0' }}>
                              <div className="data-item-icon" style={{ width: 28 }}><Database size={13} /></div>
                              <div className="data-item-content">
                                <div className="data-item-title" style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                                  <span className="badge blue">{type}</span> <span className="text-muted">×{count}</span>
                                </div>
                              </div>
                              <div style={{ fontWeight: 600, fontSize: 18, color: '#e4e4e7' }}>{count}</div>
                            </div>
                          ))}
                        </div>
                      ) : <p className="text-muted">No entity data recorded.</p>}
                    </div>
                  </div>
                </div>
              </div>
            )}

            {/* Error Logs Tab */}
            {activeTab === 'errors' && (
              <div className="card" style={{ borderTopLeftRadius: 0, borderTopRightRadius: 0 }}>
                <div style={{ padding: '12px 16px', display: 'flex', alignItems: 'center', justifyContent: 'space-between', borderBottom: '1px solid rgba(255,255,255,0.06)' }}>
                  <span style={{ fontSize: 13, color: '#a1a1aa' }}>
                    {errorLogs.length} error{errorLogs.length !== 1 ? 's' : ''} logged
                  </span>
                  {errorLogs.length > 0 && (
                    <button
                      className="btn btn-secondary btn-sm"
                      onClick={handleClearLogs}
                      disabled={clearingLogs}
                      style={{ display: 'inline-flex', alignItems: 'center', gap: 4, padding: '4px 10px', fontSize: 12, color: '#ef4444' }}
                    >
                      <Trash2 size={12} /> {clearingLogs ? 'Clearing...' : 'Clear All Logs'}
                    </button>
                  )}
                </div>
                {errorLogs.length === 0 ? (
                  <p className="text-muted" style={{ padding: 24, textAlign: 'center' }}>
                    <CheckCircle size={16} style={{ marginRight: 6, verticalAlign: 'middle', color: '#22c55e' }} />
                    No errors — all sync &amp; import operations succeeded.
                  </p>
                ) : (
                  <div className="table-wrap">
                    <table>
                      <thead>
                        <tr>
                          <th>Time</th>
                          <th>Operation</th>
                          <th>Entity Type</th>
                          <th>Error</th>
                          <th>Client</th>
                        </tr>
                      </thead>
                      <tbody>
                        {errorLogs.map(log => (
                          <tr key={log.id}>
                            <td style={{ whiteSpace: 'nowrap' }}>{formatDate(log.created_at)}</td>
                            <td><span className="badge red">{log.operation}</span></td>
                            <td>{log.entity_type ? <span className="badge amber">{log.entity_type}</span> : <span className="text-muted">—</span>}</td>
                            <td style={{ maxWidth: 400 }}>
                              <div style={{ fontSize: 12, color: '#fca5a5', wordBreak: 'break-word' }}>{log.error_message}</div>
                              {log.details && (
                                <details style={{ marginTop: 4 }}>
                                  <summary style={{ fontSize: 11, color: '#71717a', cursor: 'pointer' }}>Stack trace</summary>
                                  <pre style={{ fontSize: 10, color: '#a1a1aa', whiteSpace: 'pre-wrap', maxHeight: 150, overflow: 'auto', marginTop: 4, background: 'rgba(0,0,0,0.3)', padding: 8, borderRadius: 4 }}>{log.details}</pre>
                                </details>
                              )}
                            </td>
                            <td className="text-muted" style={{ fontFamily: 'monospace', fontSize: 11, maxWidth: 120, overflow: 'hidden', textOverflow: 'ellipsis' }}>{log.client_id || '—'}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </div>
            )}
          </>
        )}
      </div>
    </>
  );
}
