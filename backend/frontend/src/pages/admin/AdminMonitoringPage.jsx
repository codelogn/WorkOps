import { useState, useEffect, useCallback } from 'react';
import { monitoringAPI } from '../../api/client';
import { RefreshCw, Cpu, HardDrive, Database, MemoryStick, Clock } from 'lucide-react';

function ProgressBar({ value, color = '#3b82f6', label }) {
  return (
    <div style={{ marginBottom: 12 }}>
      <div className="flex justify-between items-center" style={{ marginBottom: 4 }}>
        <span className="text-sm">{label}</span>
        <span className="text-sm" style={{ color }}>{value?.toFixed(1)}%</span>
      </div>
      <div style={{ background: '#1a1b23', borderRadius: 4, height: 8, overflow: 'hidden' }}>
        <div style={{ width: `${Math.min(value || 0, 100)}%`, background: color, height: '100%', borderRadius: 4, transition: 'width 0.5s' }} />
      </div>
    </div>
  );
}

function formatBytes(bytes) {
  if (!bytes) return '0 B';
  const units = ['B', 'KB', 'MB', 'GB', 'TB'];
  const i = Math.floor(Math.log(bytes) / Math.log(1024));
  return `${(bytes / Math.pow(1024, i)).toFixed(1)} ${units[i]}`;
}

export default function AdminMonitoringPage() {
  const [info, setInfo] = useState(null);
  const [loading, setLoading] = useState(true);
  const [autoRefresh, setAutoRefresh] = useState(false);

  const fetchInfo = useCallback(() => {
    monitoringAPI.serverInfo().then(r => setInfo(r.data)).catch(console.error).finally(() => setLoading(false));
  }, []);

  useEffect(() => { fetchInfo(); }, [fetchInfo]);

  useEffect(() => {
    if (!autoRefresh) return;
    const interval = setInterval(fetchInfo, 5000);
    return () => clearInterval(interval);
  }, [autoRefresh, fetchInfo]);

  if (loading) return <div className="loading-page"><div className="spinner" /><span>Loading server info...</span></div>;
  if (!info) return <div className="loading-page">Failed to load server info</div>;

  const memUsedPct = info.memory?.percent || 0;
  const diskUsedPct = info.disk?.percent || 0;
  const cpuPct = info.cpu_percent || 0;

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>Server Monitoring</h1><p>Real-time system metrics</p></div>
        <div className="flex gap-2">
          <label className="form-checkbox btn btn-ghost" style={{ cursor: 'pointer' }}>
            <input type="checkbox" checked={autoRefresh} onChange={e => setAutoRefresh(e.target.checked)} />
            <span className="text-sm">Auto-refresh (5s)</span>
          </label>
          <button className="btn btn-ghost" onClick={fetchInfo}><RefreshCw size={16} /> Refresh</button>
        </div>
      </div>

      <div className="stat-grid">
        <div className="stat-card blue">
          <div className="stat-label"><Cpu size={14} style={{ display: 'inline', marginRight: 4 }} />CPU Usage</div>
          <div className="stat-value">{cpuPct.toFixed(1)}%</div>
          <div className="stat-sub">{info.cpu_count} cores</div>
        </div>
        <div className="stat-card green">
          <div className="stat-label"><MemoryStick size={14} style={{ display: 'inline', marginRight: 4 }} />Memory</div>
          <div className="stat-value">{memUsedPct.toFixed(1)}%</div>
          <div className="stat-sub">{formatBytes(info.memory?.used)} / {formatBytes(info.memory?.total)}</div>
        </div>
        <div className="stat-card amber">
          <div className="stat-label"><HardDrive size={14} style={{ display: 'inline', marginRight: 4 }} />Disk</div>
          <div className="stat-value">{diskUsedPct.toFixed(1)}%</div>
          <div className="stat-sub">{formatBytes(info.disk?.used)} / {formatBytes(info.disk?.total)}</div>
        </div>
        <div className="stat-card purple">
          <div className="stat-label"><Database size={14} style={{ display: 'inline', marginRight: 4 }} />Database</div>
          <div className="stat-value">{info.db_size_mb?.toFixed(1) || 0} MB</div>
          <div className="stat-sub">{info.db_connections || 0} connections</div>
        </div>
      </div>

      <div className="grid-2">
        <div className="card">
          <div className="card-header"><span className="card-title">Resource Usage</span></div>
          <ProgressBar value={cpuPct} color={cpuPct > 80 ? '#ef4444' : cpuPct > 50 ? '#f59e0b' : '#3b82f6'} label="CPU" />
          <ProgressBar value={memUsedPct} color={memUsedPct > 90 ? '#ef4444' : memUsedPct > 70 ? '#f59e0b' : '#22c55e'} label="Memory" />
          <ProgressBar value={diskUsedPct} color={diskUsedPct > 90 ? '#ef4444' : diskUsedPct > 70 ? '#f59e0b' : '#a855f7'} label="Disk" />
        </div>

        <div className="card">
          <div className="card-header"><span className="card-title">System Info</span></div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
            {[
              ['Platform', info.platform],
              ['Hostname', info.hostname],
              ['Python', info.python_version],
              ['CPU Cores', info.cpu_count],
              ['Memory Total', formatBytes(info.memory?.total)],
              ['Memory Available', formatBytes(info.memory?.available)],
              ['Disk Total', formatBytes(info.disk?.total)],
              ['Disk Free', formatBytes(info.disk?.free)],
              ['DB Connections', info.db_connections],
              ['DB Size', `${info.db_size_mb?.toFixed(2)} MB`],
              ['Logging Since', info.logging_since ? new Date(info.logging_since).toLocaleString() : 'No data'],
            ].map(([label, val]) => (
              <div key={label} className="flex justify-between" style={{ borderBottom: '1px solid #1e1f2a', paddingBottom: 8 }}>
                <span className="text-sm text-muted">{label}</span>
                <span className="text-sm" style={{ fontFamily: 'monospace' }}>{val ?? '—'}</span>
              </div>
            ))}
          </div>
        </div>
      </div>

      {info.process && (
        <div className="card mt-4">
          <div className="card-header"><span className="card-title">Application Process</span></div>
          <div className="flex gap-4" style={{ flexWrap: 'wrap' }}>
            <div className="stat-card" style={{ flex: 1, minWidth: 150 }}>
              <div className="stat-label">PID</div>
              <div style={{ fontSize: '1.2rem', fontWeight: 600 }}>{info.process.pid}</div>
            </div>
            <div className="stat-card" style={{ flex: 1, minWidth: 150 }}>
              <div className="stat-label">Process Memory</div>
              <div style={{ fontSize: '1.2rem', fontWeight: 600 }}>{info.process.memory_mb?.toFixed(1)} MB</div>
            </div>
            <div className="stat-card" style={{ flex: 1, minWidth: 150 }}>
              <div className="stat-label">Process CPU</div>
              <div style={{ fontSize: '1.2rem', fontWeight: 600 }}>{info.process.cpu_percent?.toFixed(1)}%</div>
            </div>
          </div>
        </div>
      )}
    </>
  );
}
