import { useState, useEffect, useCallback } from 'react';
import { getVersionHistory, rollbackToVersion } from '../bridge';
import type { InstanceVersion } from '../bridge';
import styles from './VersionHistoryPanel.module.css';

interface VersionHistoryPanelProps {
  instanceId: number;
  instanceName: string;
  currentVersion: number;
  onClose: () => void;
}

export default function VersionHistoryPanel({
  instanceId,
  instanceName,
  currentVersion,
  onClose,
}: VersionHistoryPanelProps) {
  const [versions, setVersions] = useState<InstanceVersion[]>([]);
  const [loading, setLoading] = useState(true);
  const [selectedVersion, setSelectedVersion] = useState<InstanceVersion | null>(null);
  const [showDiff, setShowDiff] = useState(false);
  const [rolling, setRolling] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Load version history
  const loadVersionHistory = useCallback(() => {
    setLoading(true);
    setError(null);
    getVersionHistory(instanceId);
  }, [instanceId]);

  useEffect(() => {
    loadVersionHistory();

    // Listen for version history loaded event
    const handleVersionHistoryLoaded = (event: CustomEvent<{ instanceId: number; versions: InstanceVersion[] }>) => {
      if (event.detail.instanceId === instanceId) {
        setVersions(event.detail.versions);
        setLoading(false);
      }
    };

    // Listen for rollback complete event
    const handleRollbackComplete = (event: CustomEvent<{ success: boolean; instanceId?: number; error?: string }>) => {
      setRolling(false);
      if (event.detail.success) {
        // Reload version history after successful rollback
        loadVersionHistory();
        setSelectedVersion(null);
      } else {
        setError(event.detail.error || 'Rollback failed');
      }
    };

    window.addEventListener('versionHistoryLoaded', handleVersionHistoryLoaded as EventListener);
    window.addEventListener('rollbackComplete', handleRollbackComplete as EventListener);

    return () => {
      window.removeEventListener('versionHistoryLoaded', handleVersionHistoryLoaded as EventListener);
      window.removeEventListener('rollbackComplete', handleRollbackComplete as EventListener);
    };
  }, [instanceId, loadVersionHistory]);

  const handleRollback = () => {
    if (!selectedVersion) return;
    
    if (confirm(`Rollback "${instanceName}" to version ${selectedVersion.versionNumber}?\n\nThis will save the current configuration as a new version before applying the rollback.`)) {
      setRolling(true);
      setError(null);
      rollbackToVersion(instanceId, selectedVersion.id);
    }
  };

  const formatDate = (dateStr: string) => {
    const date = new Date(dateStr);
    return date.toLocaleString(undefined, {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
    });
  };

  const formatTimeSince = (dateStr: string) => {
    const date = new Date(dateStr);
    const now = new Date();
    const diffMs = now.getTime() - date.getTime();
    const diffMins = Math.floor(diffMs / (1000 * 60));
    const diffHours = Math.floor(diffMs / (1000 * 60 * 60));
    const diffDays = Math.floor(diffMs / (1000 * 60 * 60 * 24));

    if (diffMins < 1) return 'just now';
    if (diffMins < 60) return `${diffMins}m ago`;
    if (diffHours < 24) return `${diffHours}h ago`;
    if (diffDays < 7) return `${diffDays}d ago`;
    return formatDate(dateStr);
  };

  const parseConfig = (config: string) => {
    try {
      return JSON.parse(config);
    } catch {
      return {};
    }
  };

  const renderConfigDiff = () => {
    if (!selectedVersion) return null;
    
    const versionConfig = parseConfig(selectedVersion.configuration);
    
    return (
      <div className={styles.configPreview}>
        <h4>Configuration at Version {selectedVersion.versionNumber}</h4>
        <pre className={styles.configJson}>
          {JSON.stringify(versionConfig, null, 2)}
        </pre>
      </div>
    );
  };

  return (
    <div className={styles.overlay}>
      <div className={styles.panel}>
        <div className={styles.header}>
          <div className={styles.headerContent}>
            <h2 className={styles.title}>📜 Version History</h2>
            <p className={styles.subtitle}>
              {instanceName} • Current: v{currentVersion}
            </p>
          </div>
          <button className={styles.closeBtn} onClick={onClose}>✕</button>
        </div>

        {error && (
          <div className={styles.errorBanner}>
            <span>⚠️ {error}</span>
            <button onClick={() => setError(null)}>Dismiss</button>
          </div>
        )}

        <div className={styles.content}>
          {loading ? (
            <div className={styles.loading}>
              <div className={styles.spinner}></div>
              <p>Loading version history...</p>
            </div>
          ) : versions.length === 0 ? (
            <div className={styles.empty}>
              <div className={styles.emptyIcon}>📋</div>
              <h3>No version history</h3>
              <p>Version history will be created when the instance is modified.</p>
            </div>
          ) : (
            <div className={styles.versionList}>
              {versions.map((version, index) => (
                <div
                  key={version.id}
                  className={`${styles.versionItem} ${selectedVersion?.id === version.id ? styles.selected : ''}`}
                  onClick={() => setSelectedVersion(version)}
                >
                  <div className={styles.versionHeader}>
                    <span className={styles.versionNumber}>v{version.versionNumber}</span>
                    {index === 0 && <span className={styles.latestBadge}>Latest</span>}
                  </div>
                  <div className={styles.versionMeta}>
                    <span className={styles.timestamp} title={formatDate(version.createdAt)}>
                      🕐 {formatTimeSince(version.createdAt)}
                    </span>
                  </div>
                  {version.changeNotes && (
                    <div className={styles.changeNotes}>
                      💬 {version.changeNotes}
                    </div>
                  )}
                </div>
              ))}
            </div>
          )}

          {selectedVersion && (
            <div className={styles.detailPanel}>
              <div className={styles.detailHeader}>
                <h3>Version {selectedVersion.versionNumber}</h3>
                <button
                  className={styles.toggleBtn}
                  onClick={() => setShowDiff(!showDiff)}
                >
                  {showDiff ? '📝 Hide Config' : '📝 Show Config'}
                </button>
              </div>
              
              <div className={styles.detailMeta}>
                <div className={styles.metaItem}>
                  <span className={styles.metaLabel}>Created:</span>
                  <span>{formatDate(selectedVersion.createdAt)}</span>
                </div>
                {selectedVersion.changeNotes && (
                  <div className={styles.metaItem}>
                    <span className={styles.metaLabel}>Notes:</span>
                    <span>{selectedVersion.changeNotes}</span>
                  </div>
                )}
              </div>

              {showDiff && renderConfigDiff()}
            </div>
          )}
        </div>

        <div className={styles.footer}>
          <button className={styles.secondaryBtn} onClick={onClose}>
            Close
          </button>
          <button
            className={styles.primaryBtn}
            onClick={handleRollback}
            disabled={!selectedVersion || rolling || versions.indexOf(selectedVersion) === 0}
            title={!selectedVersion ? 'Select a version to rollback' : versions.indexOf(selectedVersion) === 0 ? 'Cannot rollback to the latest version' : ''}
          >
            {rolling ? 'Rolling back...' : '↩️ Rollback to Selected'}
          </button>
        </div>
      </div>
    </div>
  );
}
