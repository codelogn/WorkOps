import { useState, useEffect, useRef } from 'react';
import './DebugPanel.css';

export interface ExecutionLogEntry {
  id: string;
  nodeId: string;
  nodeName: string;
  status: 'pending' | 'running' | 'success' | 'error' | 'paused';
  timestamp: Date;
  duration?: number;
  inputs?: Record<string, any>;
  outputs?: Record<string, any>;
  error?: string;
}

interface DebugPanelProps {
  isVisible: boolean;
  logs: ExecutionLogEntry[];
  isRunning: boolean;
  isPaused: boolean;
  pausedNodeName?: string;
  onClose: () => void;
  onClear: () => void;
  onCopyLogs: () => void;
  onStep: () => void;
  onPauseResume: () => void;
}

export default function DebugPanel({ 
  isVisible, 
  logs, 
  isRunning,
  isPaused,
  pausedNodeName,
  onClose, 
  onClear,
  onCopyLogs,
  onStep,
  onPauseResume 
}: DebugPanelProps) {
  const [expandedLogs, setExpandedLogs] = useState<Set<string>>(new Set());
  const scrollRef = useRef<HTMLDivElement>(null);

  // Auto-scroll to bottom when new logs appear
  useEffect(() => {
    if (scrollRef.current && isRunning) {
      scrollRef.current.scrollTop = scrollRef.current.scrollHeight;
    }
  }, [logs, isRunning]);

  const toggleExpand = (logId: string) => {
    const newExpanded = new Set(expandedLogs);
    if (newExpanded.has(logId)) {
      newExpanded.delete(logId);
    } else {
      newExpanded.add(logId);
    }
    setExpandedLogs(newExpanded);
  };

  const getStatusIcon = (status: ExecutionLogEntry['status']) => {
    switch (status) {
      case 'pending': return '⏳';
      case 'running': return '🔄';
      case 'success': return '✅';
      case 'error': return '❌';
      case 'paused': return '⏸️';
      default: return '•';
    }
  };

  const getStatusClass = (status: ExecutionLogEntry['status']) => {
    return `log-status-${status}`;
  };

  const formatTime = (date: Date) => {
    return date.toLocaleTimeString('en-US', { 
      hour12: false, 
      hour: '2-digit', 
      minute: '2-digit', 
      second: '2-digit',
      fractionalSecondDigits: 3
    });
  };

  const formatDuration = (ms?: number) => {
    if (ms === undefined) return '';
    if (ms < 1000) return `${ms.toFixed(0)}ms`;
    return `${(ms / 1000).toFixed(2)}s`;
  };

  const formatJson = (obj: any) => {
    try {
      return JSON.stringify(obj, null, 2);
    } catch {
      return String(obj);
    }
  };

  if (!isVisible) return null;

  return (
    <div className="debug-panel">
      <div className="debug-panel-header">
        <div className="debug-panel-title">
          <span className="debug-icon">🔍</span>
          <span>Execution Logs</span>
          {isRunning && !isPaused && <span className="running-indicator">Running...</span>}
          {isPaused && (
            <span className="paused-indicator">
              ⏸️ Paused{pausedNodeName ? ` at: ${pausedNodeName}` : ''}
            </span>
          )}
          <span className="log-count">({logs.length} entries)</span>
        </div>
        <div className="debug-panel-actions">
          {isRunning && (
            <>
              <button 
                className="debug-btn step-btn" 
                onClick={onStep} 
                title="Execute next step"
                disabled={!isPaused}
              >
                ▶️ Step
              </button>
              <button 
                className="debug-btn pause-btn" 
                onClick={onPauseResume} 
                title={isPaused ? "Resume execution" : "Pause execution"}
              >
                {isPaused ? '⏵ Resume' : '⏸ Pause'}
              </button>
            </>
          )}
          <button className="debug-btn" onClick={onCopyLogs} title="Copy logs to clipboard">
            📋 Copy
          </button>
          <button className="debug-btn" onClick={onClear} title="Clear logs">
            🗑️ Clear
          </button>
          <button className="debug-btn close-btn" onClick={onClose} title="Close panel">
            ✕
          </button>
        </div>
      </div>
      
      <div className="debug-panel-content" ref={scrollRef}>
        {logs.length === 0 ? (
          <div className="empty-logs">
            <p>No execution logs yet</p>
            <small>Click "Run Debug" to execute the workflow</small>
          </div>
        ) : (
          <div className="log-entries">
            {logs.map((log) => (
              <div 
                key={log.id} 
                className={`log-entry ${getStatusClass(log.status)} ${expandedLogs.has(log.id) ? 'expanded' : ''}`}
              >
                <div className="log-entry-header" onClick={() => toggleExpand(log.id)}>
                  <span className="log-status-icon">{getStatusIcon(log.status)}</span>
                  <span className="log-time">{formatTime(log.timestamp)}</span>
                  <span className="log-node-name">{log.nodeName}</span>
                  {log.duration !== undefined && (
                    <span className="log-duration">{formatDuration(log.duration)}</span>
                  )}
                  <span className="log-expand-icon">
                    {expandedLogs.has(log.id) ? '▼' : '▶'}
                  </span>
                </div>
                
                {expandedLogs.has(log.id) && (
                  <div className="log-entry-details">
                    {log.inputs && Object.keys(log.inputs).length > 0 && (
                      <div className="log-section">
                        <div className="log-section-title">📥 Inputs</div>
                        <pre className="log-json">{formatJson(log.inputs)}</pre>
                      </div>
                    )}
                    
                    {log.outputs && Object.keys(log.outputs).length > 0 && (
                      <div className="log-section">
                        <div className="log-section-title">📤 Outputs</div>
                        <pre className="log-json">{formatJson(log.outputs)}</pre>
                      </div>
                    )}
                    
                    {log.error && (
                      <div className="log-section error-section">
                        <div className="log-section-title">⚠️ Error</div>
                        <pre className="log-error">{log.error}</pre>
                      </div>
                    )}
                  </div>
                )}
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}
