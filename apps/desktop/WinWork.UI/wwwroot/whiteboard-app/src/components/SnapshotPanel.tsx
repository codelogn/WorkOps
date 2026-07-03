import { useState } from 'react';
import type { WhiteboardSnapshot } from '../bridge';

interface SnapshotPanelProps {
  snapshots: WhiteboardSnapshot[];
  onSave: (name: string) => void;
  onRestore: (sceneJson: string) => void;
  onDelete: (id: number) => void;
  onClose: () => void;
}

export function SnapshotPanel({ snapshots, onSave, onDelete, onClose }: SnapshotPanelProps) {
  const [name, setName] = useState('');

  const handleSave = () => {
    if (!name.trim()) return;
    onSave(name.trim());
    setName('');
  };

  return (
    <div className="wb-panel wb-snapshot-panel">
      <button className="wb-panel-close" onClick={onClose}>✕</button>
      <h3>🕐 Version History</h3>
      <div className="wb-snapshot-save">
        <input
          placeholder="Snapshot name…"
          value={name}
          onChange={(e) => setName(e.target.value)}
          onKeyDown={(e) => e.key === 'Enter' && handleSave()}
        />
        <button onClick={handleSave}>Save</button>
      </div>
      {snapshots.length === 0 && <p style={{ opacity: 0.5, fontSize: 12 }}>No snapshots yet.</p>}
      {snapshots.map((snap) => (
        <div key={snap.id} className="wb-snapshot-item">
          <div style={{ flex: 1 }}>
            <div className="name">{snap.name}</div>
            <div className="date">{new Date(snap.createdAt).toLocaleString()}</div>
          </div>
          <button onClick={() => onDelete(snap.id)}>✕</button>
        </div>
      ))}
    </div>
  );
}
