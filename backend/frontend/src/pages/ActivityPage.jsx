import { useState, useEffect, useCallback } from 'react';
import { monitoringAPI } from '../api/client';
import { RefreshCw, Filter, Activity, Monitor, Globe } from 'lucide-react';

export default function ActivityPage() {
  const [logs, setLogs] = useState([]);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [pages, setPages] = useState(1);
  const [summary, setSummary] = useState(null);
  const [loading, setLoading] = useState(true);
  const [filters, setFilters] = useState({ method: '', path: '', status: '' });
  const perPage = 50;

  const fetchLogs = useCallback(() => {
    setLoading(true);
    const params = { page, per_page: perPage };
    if (filters.method) params.method = filters.method;
    if (filters.path) params.path = filters.path;
    if (filters.status) params.status = filters.status;
    monitoringAPI.myActivity(params).then(r => {
      setLogs(r.data.logs || []);
      setTotal(r.data.total || 0);
      setPages(r.data.pages || 1);
      setSummary(r.data.summary || null);
    }).catch(console.error).finally(() => setLoading(false));
  }, [page, filters]);

  useEffect(() => { fetchLogs(); }, [fetchLogs]);

  const statusColor = (s) => {
    if (s < 300) return 'green';
    if (s < 400) return 'blue';
    if (s < 500) return 'amber';
    return 'red';
  };

  const methodColor = (m) => {
    const map = { GET: 'blue', POST: 'green', PUT: 'amber', DELETE: 'red', PATCH: 'purple' };
    return map[m] || 'gray';
  };

  // Classify source from user_agent
  const getSource = (ua) => {
    if (!ua) return 'Unknown';
    if (ua.includes('WinWork')) return 'Desktop';
    return 'Web';
  };

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>Activity Logs</h1><p>Your API request history</p></div>
        <button className="btn btn-ghost" onClick={fetchLogs}><RefreshCw size={16} /> Refresh</button>
      </div>

      {/* Summary Cards */}
      {summary && (
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))', gap: 12, marginBottom: 16 }}>
          <div className="card" style={{ padding: '16px 20px' }}>
            <div className="text-sm text-muted">Requests (24h)</div>
            <div style={{ fontSize: '1.5rem', fontWeight: 700, marginTop: 4 }}>{summary.requests_24h}</div>
          </div>
          <div className="card" style={{ padding: '16px 20px' }}>
            <div className="text-sm text-muted" style={{ display: 'flex', alignItems: 'center', gap: 4 }}>
              <Monitor size={13} /> Desktop
            </div>
            <div style={{ fontSize: '1.5rem', fontWeight: 700, marginTop: 4 }}>{summary.desktop_requests_24h}</div>
          </div>
          <div className="card" style={{ padding: '16px 20px' }}>
            <div className="text-sm text-muted" style={{ display: 'flex', alignItems: 'center', gap: 4 }}>
              <Globe size={13} /> Web
            </div>
            <div style={{ fontSize: '1.5rem', fontWeight: 700, marginTop: 4 }}>{summary.web_requests_24h}</div>
          </div>
          <div className="card" style={{ padding: '16px 20px' }}>
            <div className="text-sm text-muted" style={{ color: summary.errors_24h > 0 ? '#fca5a5' : undefined }}>Errors (24h)</div>
            <div style={{ fontSize: '1.5rem', fontWeight: 700, marginTop: 4, color: summary.errors_24h > 0 ? '#ef4444' : undefined }}>
              {summary.errors_24h}
            </div>
          </div>
        </div>
      )}

      {/* Filters */}
      <div className="card mb-4">
        <div className="flex gap-4 items-center" style={{ flexWrap: 'wrap' }}>
          <Filter size={16} style={{ color: '#71717a' }} />
          <select className="form-select" style={{ width: 120 }} value={filters.method}
            onChange={e => { setFilters({ ...filters, method: e.target.value }); setPage(1); }}>
            <option value="">All Methods</option>
            {['GET', 'POST', 'PUT', 'DELETE', 'PATCH'].map(m => <option key={m} value={m}>{m}</option>)}
          </select>
          <input className="form-input" style={{ width: 200 }} placeholder="Filter by path..."
            value={filters.path} onChange={e => { setFilters({ ...filters, path: e.target.value }); setPage(1); }} />
          <select className="form-select" style={{ width: 140 }} value={filters.status}
            onChange={e => { setFilters({ ...filters, status: e.target.value }); setPage(1); }}>
            <option value="">All Status</option>
            <option value="200">200 OK</option>
            <option value="400">400 Bad Request</option>
            <option value="401">401 Unauthorized</option>
            <option value="404">404 Not Found</option>
            <option value="500">500 Server Error</option>
          </select>
          {Object.values(filters).some(Boolean) && (
            <button className="btn btn-ghost btn-sm" onClick={() => { setFilters({ method: '', path: '', status: '' }); setPage(1); }}>Clear</button>
          )}
        </div>
      </div>

      {/* Logs Table */}
      <div className="card">
        {loading ? (
          <div className="loading-page"><div className="spinner" /></div>
        ) : (
          <>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr><th>Time</th><th>Source</th><th>Method</th><th>Path</th><th>Status</th><th>Duration</th></tr>
                </thead>
                <tbody>
                  {logs.map(log => (
                    <tr key={log.id}>
                      <td className="text-sm text-muted" style={{ whiteSpace: 'nowrap' }}>
                        {new Date(log.created_at).toLocaleString()}
                      </td>
                      <td>
                        <span className={`badge ${getSource(log.user_agent) === 'Desktop' ? 'purple' : 'blue'}`}>
                          {getSource(log.user_agent)}
                        </span>
                      </td>
                      <td><span className={`badge ${methodColor(log.method)}`}>{log.method}</span></td>
                      <td style={{ fontFamily: 'monospace', fontSize: '0.8rem', maxWidth: 300, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                        {log.path}
                      </td>
                      <td><span className={`badge ${statusColor(log.status_code)}`}>{log.status_code}</span></td>
                      <td className="text-sm">{log.duration_ms != null ? `${log.duration_ms.toFixed(1)}ms` : '—'}</td>
                    </tr>
                  ))}
                  {logs.length === 0 && <tr><td colSpan={6} style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No activity yet</td></tr>}
                </tbody>
              </table>
            </div>
            {pages > 1 && (
              <div className="pagination">
                <button disabled={page <= 1} onClick={() => setPage(p => p - 1)}>Previous</button>
                <span>Page {page} of {pages} ({total.toLocaleString()} total)</span>
                <button disabled={page >= pages} onClick={() => setPage(p => p + 1)}>Next</button>
              </div>
            )}
          </>
        )}
      </div>
    </>
  );
}
