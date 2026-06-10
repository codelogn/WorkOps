import { useState, useEffect } from 'react';
import { monitoringAPI } from '../../api/client';
import { Users, Link2, Activity, AlertTriangle, TrendingUp } from 'lucide-react';
import { BarChart, Bar, XAxis, YAxis, Tooltip, ResponsiveContainer, PieChart, Pie, Cell } from 'recharts';

const COLORS = ['#3b82f6', '#22c55e', '#f59e0b', '#ef4444', '#a855f7', '#06b6d4'];

export default function AdminDashboardPage() {
  const [data, setData] = useState(null);
  const [summary, setSummary] = useState(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    Promise.all([
      monitoringAPI.dashboard(),
      monitoringAPI.accessLogsSummary({ hours: 24 }),
    ]).then(([d, s]) => {
      setData(d.data);
      setSummary(s.data);
    }).catch(console.error).finally(() => setLoading(false));
  }, []);

  if (loading) return <div className="loading-page"><div className="spinner" /><span>Loading dashboard...</span></div>;
  if (!data) return <div className="loading-page">Failed to load dashboard data</div>;

  const methodData = summary?.by_method ? Object.entries(summary.by_method).map(([name, value]) => ({ name, value })) : [];
  const statusData = summary?.by_status ? Object.entries(summary.by_status).map(([name, value]) => ({ name: `${name}xx`, value })) : [];
  const hourlyData = summary?.requests_per_hour || [];

  return (
    <>
      <div className="page-header">
        <h1>Admin Dashboard</h1>
        <p>System overview and analytics</p>
      </div>

      <div className="stat-grid">
        <div className="stat-card blue">
          <div className="stat-label"><Users size={14} style={{ display: 'inline', marginRight: 4 }} />Total Users</div>
          <div className="stat-value">{data.users?.total || 0}</div>
          <div className="stat-sub">{data.users?.admins || 0} admins</div>
        </div>
        <div className="stat-card green">
          <div className="stat-label"><Link2 size={14} style={{ display: 'inline', marginRight: 4 }} />Content Items</div>
          <div className="stat-value">{(data.content?.links || 0) + (data.content?.tags || 0) + (data.content?.apps || 0)}</div>
          <div className="stat-sub">{data.content?.links} links, {data.content?.tags} tags, {data.content?.apps} apps</div>
        </div>
        <div className="stat-card amber">
          <div className="stat-label"><Activity size={14} style={{ display: 'inline', marginRight: 4 }} />Requests (24h)</div>
          <div className="stat-value">{data.activity?.requests_24h || 0}</div>
          <div className="stat-sub">{data.activity?.requests_7d || 0} in last 7 days</div>
        </div>
        <div className="stat-card red">
          <div className="stat-label"><AlertTriangle size={14} style={{ display: 'inline', marginRight: 4 }} />Error Rate</div>
          <div className="stat-value">{summary?.error_rate ? `${summary.error_rate.toFixed(1)}%` : '0%'}</div>
          <div className="stat-sub">Avg response: {summary?.avg_response_ms?.toFixed(0) || 0}ms</div>
        </div>
      </div>

      <div className="grid-2 mb-4">
        <div className="card">
          <div className="card-header"><span className="card-title">Requests per Hour (24h)</span></div>
          <ResponsiveContainer width="100%" height={250}>
            <BarChart data={hourlyData}>
              <XAxis dataKey="hour" tick={{ fill: '#71717a', fontSize: 11 }} />
              <YAxis tick={{ fill: '#71717a', fontSize: 11 }} />
              <Tooltip contentStyle={{ background: '#1a1b23', border: '1px solid #27272a', borderRadius: 8, color: '#e4e4e7' }} />
              <Bar dataKey="count" fill="#3b82f6" radius={[4, 4, 0, 0]} />
            </BarChart>
          </ResponsiveContainer>
        </div>
        <div className="card">
          <div className="card-header"><span className="card-title">Requests by Method</span></div>
          <ResponsiveContainer width="100%" height={250}>
            <PieChart>
              <Pie data={methodData} dataKey="value" nameKey="name" cx="50%" cy="50%" outerRadius={80} label={({ name, percent }) => `${name} ${(percent * 100).toFixed(0)}%`}>
                {methodData.map((_, i) => <Cell key={i} fill={COLORS[i % COLORS.length]} />)}
              </Pie>
              <Tooltip contentStyle={{ background: '#1a1b23', border: '1px solid #27272a', borderRadius: 8, color: '#e4e4e7' }} />
            </PieChart>
          </ResponsiveContainer>
        </div>
      </div>

      <div className="grid-2">
        <div className="card">
          <div className="card-header"><span className="card-title">Top Endpoints</span></div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Path</th><th>Requests</th></tr></thead>
              <tbody>
                {(summary?.top_paths || []).slice(0, 10).map((row, i) => {
                  const path = row?.path ?? row?.[0] ?? '';
                  const count = row?.count ?? row?.[1] ?? 0;
                  return <tr key={i}><td style={{ fontFamily: 'monospace', fontSize: '0.8rem' }}>{path}</td><td>{count}</td></tr>;
                })}
              </tbody>
            </table>
          </div>
        </div>
        <div className="card">
          <div className="card-header"><span className="card-title">Users Overview</span></div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>User</th><th>Links</th><th>Requests (24h)</th><th>Role</th></tr></thead>
              <tbody>
                {(data.users_detail || []).map((u) => (
                  <tr key={u.id}>
                    <td>{u.username}</td>
                    <td>{u.link_count}</td>
                    <td>{u.request_count_24h || 0}</td>
                    <td><span className={`badge ${u.is_admin ? 'amber' : 'blue'}`}>{u.is_admin ? 'Admin' : 'User'}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </>
  );
}
