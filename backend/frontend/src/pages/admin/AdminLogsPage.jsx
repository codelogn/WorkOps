import { useState, useEffect, useCallback } from 'react';
import { monitoringAPI } from '../../api/client';
import { RefreshCw, Filter } from 'lucide-react';

export default function AdminLogsPage() {
  const [logs, setLogs] = useState([]);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const [pages, setPages] = useState(1);
  const [loading, setLoading] = useState(true);
  const [filters, setFilters] = useState({ method: '', path: '', status: '', user_id: '' });
  const perPage = 50;

  const fetchLogs = useCallback(() => {
    setLoading(true);
    const params = { page, per_page: perPage };
    if (filters.method) params.method = filters.method;
    if (filters.path) params.path = filters.path;
    if (filters.status) params.status = filters.status;
    if (filters.user_id) params.user_id = filters.user_id;
    monitoringAPI.accessLogs(params).then(r => {
      setLogs(r.data.logs || []);
      setTotal(r.data.total || 0);
      setPages(r.data.pages || 1);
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

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>Access Logs</h1><p>{total.toLocaleString()} total records</p></div>
        <button className="btn btn-ghost" onClick={fetchLogs}><RefreshCw size={16} /> Refresh</button>
      </div>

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
            <option value="2xx">2xx Success</option>
            <option value="3xx">3xx Redirect</option>
            <option value="4xx">4xx Client Error</option>
            <option value="5xx">5xx Server Error</option>
          </select>
          <input className="form-input" style={{ width: 130 }} placeholder="User ID"
            value={filters.user_id} onChange={e => { setFilters({ ...filters, user_id: e.target.value }); setPage(1); }} />
          {Object.values(filters).some(Boolean) && (
            <button className="btn btn-ghost btn-sm" onClick={() => { setFilters({ method: '', path: '', status: '', user_id: '' }); setPage(1); }}>Clear</button>
          )}
        </div>
      </div>

      <div className="card">
        {loading ? (
          <div className="loading-page"><div className="spinner" /></div>
        ) : (
          <>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr><th>Time</th><th>Method</th><th>Path</th><th>Status</th><th>User</th><th>IP</th><th>Duration</th></tr>
                </thead>
                <tbody>
                  {logs.map(log => (
                    <tr key={log.id}>
                      <td className="text-sm text-muted" style={{ whiteSpace: 'nowrap' }}>
                        {new Date(log.created_at).toLocaleString()}
                      </td>
                      <td><span className={`badge ${methodColor(log.method)}`}>{log.method}</span></td>
                      <td style={{ fontFamily: 'monospace', fontSize: '0.8rem', maxWidth: 300, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{log.path}</td>
                      <td><span className={`badge ${statusColor(log.status_code)}`}>{log.status_code}</span></td>
                      <td>{log.username || '—'}</td>
                      <td className="text-sm text-muted">{log.ip_address}</td>
                      <td className="text-sm">{log.duration_ms != null ? `${log.duration_ms.toFixed(1)}ms` : '—'}</td>
                    </tr>
                  ))}
                  {logs.length === 0 && <tr><td colSpan={7} style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>No logs found</td></tr>}
                </tbody>
              </table>
            </div>
            <div className="pagination">
              <button disabled={page <= 1} onClick={() => setPage(p => p - 1)}>Previous</button>
              <span>Page {page} of {pages}</span>
              <button disabled={page >= pages} onClick={() => setPage(p => p + 1)}>Next</button>
            </div>
          </>
        )}
      </div>
    </>
  );
}
