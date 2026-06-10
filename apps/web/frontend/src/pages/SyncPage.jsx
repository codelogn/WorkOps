import { useState, useEffect } from 'react';
import { syncAPI } from '../api/client';
import { RefreshCw, AlertCircle, Trash2, CheckCircle, Clock, Database, Users, Activity, X } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

const ENTITY_LABELS = {
  link: 'Links', tag: 'Tags', link_tag: 'Link-Tags',
  app_settings: 'App Settings', app_setting: 'App Setting',
  notification: 'Notifications', hot_nav: 'HotNavs', hot_nav_root: 'HotNav Roots',
  app: 'Apps', app_version: 'App Versions', app_execution_log: 'Execution Logs',
  app_step: 'App Steps', step_connection: 'Step Connections', app_trigger: 'App Triggers',
  component_type: 'Component Types', component_instance: 'Component Instances',
  instance_version: 'Instance Versions',
};

function formatDate(iso) {
  if (!iso) return '—';
  return new Date(iso).toLocaleString(undefined, { dateStyle: 'short', timeStyle: 'medium' });
}

function ConflictModal({ conflict, onClose, onResolved }) {
  const [resolving, setResolving] = useState(false);
  const serverData = (() => { try { return JSON.parse(conflict.conflict_data || '{}'); } catch { return {}; } })();

  const resolve = async (resolution) => {
    setResolving(true);
    try {
      await syncAPI.resolveConflict({
        entity_type: conflict.entity_type,
        entity_id: conflict.entity_id,
        resolution,
      });
      onResolved();
    } catch { alert('Failed to resolve conflict'); } finally { setResolving(false); }
  };

  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className="modal" style={{ maxWidth: 700 }} onClick={e => e.stopPropagation()}>
        <div className="flex justify-between items-center" style={{ marginBottom: 20 }}>
          <h2 className="modal-title" style={{ margin: 0 }}>Resolve Conflict</h2>
          <button className="btn btn-ghost btn-sm" onClick={onClose}><X size={16} /></button>
        </div>
        <div className="text-sm text-muted" style={{ marginBottom: 12 }}>
          Entity: <strong>{ENTITY_LABELS[conflict.entity_type] || conflict.entity_type}</strong> #{conflict.entity_id} · Client: {conflict.client_id || '—'}
        </div>
        <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 16, marginBottom: 20 }}>
          <div>
            <div style={{ fontWeight: 600, marginBottom: 8, color: '#3b82f6' }}>Server Version (current)</div>
            <pre style={{ background: '#0f0f10', border: '1px solid #27272a', borderRadius: 6, padding: 12, fontSize: 11, overflowX: 'auto', maxHeight: 300 }}>
              {JSON.stringify(serverData, null, 2)}
            </pre>
          </div>
          <div>
            <div style={{ fontWeight: 600, marginBottom: 8, color: '#f59e0b' }}>Client Version (incoming)</div>
            <pre style={{ background: '#0f0f10', border: '1px solid #27272a', borderRadius: 6, padding: 12, fontSize: 11, overflowX: 'auto', maxHeight: 300 }}>
              {conflict.conflict_data || '(no data)'}
            </pre>
          </div>
        </div>
        <div className="flex gap-3">
          <button className="btn btn-primary" onClick={() => resolve('keep_server')} disabled={resolving}>Keep Server</button>
          <button className="btn btn-ghost" style={{ borderColor: '#f59e0b', color: '#f59e0b' }} onClick={() => resolve('keep_client')} disabled={resolving}>Keep Client</button>
          <button className="btn btn-ghost" onClick={onClose} disabled={resolving}>Cancel</button>
        </div>
      </div>
    </div>
  );
}

function StatCard({ icon: Icon, label, value, color }) {
  return (
    <div style={{
      background: '#18181b', border: '1px solid #3f3f46',
      borderRadius: 10, padding: '16px 20px',
      display: 'flex', alignItems: 'center', gap: 14,
    }}>
      <div style={{
        width: 40, height: 40, borderRadius: 8,
        background: color + '20', display: 'flex', alignItems: 'center', justifyContent: 'center',
      }}>
        <Icon size={20} style={{ color }} />
      </div>
      <div>
        <div style={{ fontSize: 22, fontWeight: 700, color: '#f4f4f5' }}>{value ?? '—'}</div>
        <div style={{ fontSize: 12, color: '#71717a' }}>{label}</div>
      </div>
    </div>
  );
}

export default function SyncPage() {
  const [activity, setActivity] = useState(null);
  const [errorLogs, setErrorLogs] = useState([]);
  const [status, setStatus] = useState(null);
  const [loading, setLoading] = useState(true);
  const [clearingErrors, setClearingErrors] = useState(false);
  const [conflictModal, setConflictModal] = useState(null);

  const fetchAll = () => {
    setLoading(true);
    Promise.all([
      syncAPI.activity({ limit: 30 }),
      syncAPI.errorLogs({ limit: 30 }),
      syncAPI.status(),
    ]).then(([actRes, errRes, statusRes]) => {
      setActivity(actRes.data);
      const e = errRes.data;
      setErrorLogs(Array.isArray(e) ? e : e.logs || []);
      setStatus(statusRes.data?.sync_status || {});
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetchAll, []);

  const handleClearErrors = async () => {
    if (!confirm('Clear all sync error logs?')) return;
    setClearingErrors(true);
    try { await syncAPI.clearErrorLogs(); setErrorLogs([]); }
    catch { alert('Failed to clear error logs'); }
    finally { setClearingErrors(false); }
  };

  const summary = activity?.summary || {};
  const entries = activity?.entries || [];
  const activeLock = activity?.active_lock;

  const totalRecords = Object.values(status || {})
    .reduce((s, v) => s + (v.total_sync_records || 0), 0);

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div><h1>Sync</h1><p>Desktop ↔ server synchronisation status</p></div>
        <button className="btn btn-ghost" onClick={fetchAll}><RefreshCw size={14} /> Refresh</button>
      </div>

      <AppDataBanner />

      {loading ? (
        <div className="loading-page"><div className="spinner" /></div>
      ) : (
        <>
          {/* Summary cards */}
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(200px, 1fr))', gap: 12, marginBottom: 24 }}>
            <StatCard icon={Clock} label="Last Sync" value={summary.last_sync_at ? formatDate(summary.last_sync_at) : 'Never'} color="#3b82f6" />
            <StatCard icon={Database} label="Total Sync Records" value={totalRecords.toLocaleString()} color="#8b5cf6" />
            <StatCard icon={Users} label="Active Clients" value={summary.distinct_clients ?? 0} color="#06b6d4" />
            <StatCard icon={AlertCircle} label="Unresolved Conflicts" value={summary.unresolved_conflicts ?? 0} color={summary.unresolved_conflicts > 0 ? '#ef4444' : '#22c55e'} />
          </div>

          {/* Active lock warning */}
          {activeLock && (
            <div style={{
              background: '#451a03', border: '1px solid #92400e',
              borderRadius: 8, padding: '10px 16px', marginBottom: 16,
              display: 'flex', gap: 8, alignItems: 'center', color: '#fde68a', fontSize: 13,
            }}>
              <AlertCircle size={16} style={{ flexShrink: 0 }} />
              <span>Active sync lock from client <strong>{activeLock.client_id}</strong> — expires {formatDate(activeLock.expires_at)}</span>
            </div>
          )}

          {/* Entity breakdown + recent activity side-by-side */}
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 16, marginBottom: 16 }}>
            {/* Entity status */}
            <div className="card" style={{ padding: 0 }}>
              <div style={{ padding: '14px 18px', borderBottom: '1px solid #27272a', display: 'flex', alignItems: 'center', gap: 8 }}>
                <Database size={16} style={{ color: '#a1a1aa' }} />
                <span style={{ fontWeight: 600, fontSize: 14 }}>Entity Sync Versions</span>
              </div>
              <div style={{ overflow: 'auto', maxHeight: 340 }}>
                <table style={{ width: '100%', fontSize: 12, borderCollapse: 'collapse' }}>
                  <thead>
                    <tr style={{ color: '#71717a', textAlign: 'left', borderBottom: '1px solid #27272a' }}>
                      <th style={{ padding: '8px 18px' }}>Entity</th>
                      <th style={{ padding: '8px 12px', textAlign: 'right' }}>Records</th>
                      <th style={{ padding: '8px 18px 8px 12px', textAlign: 'right' }}>Max Version</th>
                    </tr>
                  </thead>
                  <tbody>
                    {Object.entries(status || {}).map(([type, s]) => (
                      <tr key={type} style={{ borderBottom: '1px solid #1a1a23' }}>
                        <td style={{ padding: '7px 18px', color: '#e4e4e7' }}>{ENTITY_LABELS[type] || type}</td>
                        <td style={{ padding: '7px 12px', textAlign: 'right', color: '#a1a1aa' }}>{s.total_sync_records.toLocaleString()}</td>
                        <td style={{ padding: '7px 18px 7px 12px', textAlign: 'right', color: '#a1a1aa' }}>v{s.max_sync_version}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>

            {/* Action summary */}
            <div className="card" style={{ padding: 0 }}>
              <div style={{ padding: '14px 18px', borderBottom: '1px solid #27272a', display: 'flex', alignItems: 'center', gap: 8 }}>
                <Activity size={16} style={{ color: '#a1a1aa' }} />
                <span style={{ fontWeight: 600, fontSize: 14 }}>Operations</span>
              </div>
              <div style={{ padding: '16px 18px', display: 'flex', flexDirection: 'column', gap: 12 }}>
                {Object.entries(summary.by_action || {}).map(([action, count]) => (
                  <div key={action} style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                    <span style={{ fontSize: 13, textTransform: 'capitalize', color: '#e4e4e7' }}>{action}</span>
                    <span style={{ fontSize: 18, fontWeight: 700, color: action === 'delete' ? '#ef4444' : action === 'create' ? '#22c55e' : '#3b82f6' }}>
                      {count.toLocaleString()}
                    </span>
                  </div>
                ))}
                {!Object.keys(summary.by_action || {}).length && (
                  <p style={{ color: '#52525b', fontSize: 13, margin: 0 }}>No sync activity recorded</p>
                )}
              </div>
            </div>
          </div>

          {/* Recent activity */}
          <div className="card" style={{ padding: 0, marginBottom: 16 }}>
            <div style={{ padding: '14px 18px', borderBottom: '1px solid #27272a', display: 'flex', alignItems: 'center', gap: 8 }}>
              <Activity size={16} style={{ color: '#a1a1aa' }} />
              <span style={{ fontWeight: 600, fontSize: 14 }}>Recent Activity</span>
              <span style={{ color: '#52525b', fontSize: 12 }}>(last 30)</span>
            </div>
            <div style={{ overflow: 'auto', maxHeight: 300 }}>
              {entries.length === 0 ? (
                <p style={{ textAlign: 'center', color: '#52525b', padding: 24, fontSize: 13 }}>No activity yet</p>
              ) : (
                <table style={{ width: '100%', fontSize: 12, borderCollapse: 'collapse' }}>
                  <thead>
                    <tr style={{ color: '#71717a', textAlign: 'left', borderBottom: '1px solid #27272a' }}>
                      <th style={{ padding: '8px 18px' }}>Time</th>
                      <th style={{ padding: '8px 12px' }}>Entity</th>
                      <th style={{ padding: '8px 12px' }}>Action</th>
                      <th style={{ padding: '8px 12px' }}>Client</th>
                      <th style={{ padding: '8px 18px 8px 12px', textAlign: 'right' }}>Ver.</th>
                    </tr>
                  </thead>
                  <tbody>
                    {entries.map((e, i) => (
                      <tr key={i} style={{ borderBottom: '1px solid #1a1a23' }}>
                        <td style={{ padding: '6px 18px', color: '#71717a', whiteSpace: 'nowrap' }}>{formatDate(e.changed_at)}</td>
                        <td style={{ padding: '6px 12px', color: '#e4e4e7' }}>{ENTITY_LABELS[e.entity_type] || e.entity_type}</td>
                        <td style={{ padding: '6px 12px' }}>
                          <span style={{
                            fontSize: 11, padding: '2px 7px', borderRadius: 4,
                            background: e.action === 'create' ? '#14532d' : e.action === 'delete' ? '#450a0a' : '#1e3a5f',
                            color: e.action === 'create' ? '#4ade80' : e.action === 'delete' ? '#f87171' : '#93c5fd',
                          }}>{e.action}</span>
                        </td>
                        <td style={{ padding: '6px 12px', color: '#71717a', fontFamily: 'monospace', fontSize: 11 }}>{e.client_id || '—'}</td>
                        <td style={{ padding: '6px 18px 6px 12px', textAlign: 'right', color: '#52525b' }}>v{e.sync_version}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </div>
          </div>

          {/* Conflicts */}
          {entries.filter(e => e.has_conflict && !e.conflict_resolved).length > 0 && (
            <div className="card" style={{ padding: 0, marginBottom: 16, border: '1px solid #92400e' }}>
              <div style={{ padding: '14px 18px', borderBottom: '1px solid #27272a', display: 'flex', alignItems: 'center', gap: 8 }}>
                <AlertCircle size={16} style={{ color: '#f59e0b' }} />
                <span style={{ fontWeight: 600, fontSize: 14, color: '#f59e0b' }}>Unresolved Conflicts</span>
                <span style={{ fontSize: 12, padding: '1px 8px', borderRadius: 10, background: '#451a03', color: '#fde68a' }}>
                  {entries.filter(e => e.has_conflict && !e.conflict_resolved).length}
                </span>
              </div>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr><th>Entity</th><th>ID</th><th>Client</th><th>Time</th><th></th></tr>
                  </thead>
                  <tbody>
                    {entries.filter(e => e.has_conflict && !e.conflict_resolved).map((e, i) => (
                      <tr key={i}>
                        <td>{ENTITY_LABELS[e.entity_type] || e.entity_type}</td>
                        <td className="text-sm">#{e.entity_id}</td>
                        <td className="text-sm text-muted" style={{ fontFamily: 'monospace' }}>{e.client_id || '—'}</td>
                        <td className="text-sm text-muted">{formatDate(e.changed_at)}</td>
                        <td>
                          <button className="btn btn-ghost btn-sm" style={{ color: '#f59e0b' }} onClick={() => setConflictModal(e)}>
                            Resolve
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {/* Error logs */}
          <div className="card" style={{ padding: 0 }}>
            <div style={{ padding: '14px 18px', borderBottom: '1px solid #27272a', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
              <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                <AlertCircle size={16} style={{ color: errorLogs.length > 0 ? '#ef4444' : '#a1a1aa' }} />
                <span style={{ fontWeight: 600, fontSize: 14 }}>Error Logs</span>
                {errorLogs.length > 0 && (
                  <span style={{ fontSize: 12, padding: '1px 8px', borderRadius: 10, background: '#450a0a', color: '#f87171' }}>
                    {errorLogs.length}
                  </span>
                )}
              </div>
              {errorLogs.length > 0 && (
                <button className="btn btn-ghost btn-sm" style={{ color: '#ef4444' }} onClick={handleClearErrors} disabled={clearingErrors}>
                  <Trash2 size={12} /> {clearingErrors ? 'Clearing…' : 'Clear all'}
                </button>
              )}
            </div>
            <div style={{ overflow: 'auto', maxHeight: 280 }}>
              {errorLogs.length === 0 ? (
                <div style={{ display: 'flex', alignItems: 'center', gap: 8, padding: '16px 18px', color: '#22c55e', fontSize: 13 }}>
                  <CheckCircle size={16} /> No sync errors
                </div>
              ) : (
                <div className="data-list" style={{ padding: '8px 0' }}>
                  {errorLogs.map((log, i) => (
                    <div key={i} style={{ padding: '10px 18px', borderBottom: '1px solid #1a1a23' }}>
                      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 4 }}>
                        <span style={{ fontSize: 12, fontWeight: 600, color: '#f87171' }}>{log.operation}</span>
                        <span style={{ fontSize: 11, color: '#52525b' }}>{formatDate(log.created_at)}</span>
                      </div>
                      <div style={{ fontSize: 12, color: '#e4e4e7', marginBottom: log.entity_type ? 4 : 0 }}>{log.error_message}</div>
                      {log.entity_type && (
                        <div style={{ fontSize: 11, color: '#71717a' }}>Entity: {ENTITY_LABELS[log.entity_type] || log.entity_type}</div>
                      )}
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>
        </>
      )}

      {conflictModal && (
        <ConflictModal
          conflict={conflictModal}
          onClose={() => setConflictModal(null)}
          onResolved={() => { setConflictModal(null); fetchAll(); }}
        />
      )}
    </>
  );
}
