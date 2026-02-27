"""Sync metadata model - tracks sync state per entity type per user."""
from datetime import datetime, timezone
from app.database import db


class SyncMetadata(db.Model):
    """Tracks sync state and change history for bidirectional sync."""
    __tablename__ = 'sync_metadata'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    
    entity_type = db.Column(db.String(50), nullable=False)  # 'link', 'tag', 'app', etc.
    entity_id = db.Column(db.Integer, nullable=False)  # Server-side ID
    local_id = db.Column(db.Integer, nullable=True)  # Client-side SQLite ID
    client_id = db.Column(db.String(100), nullable=True)  # Identifies which desktop client
    
    action = db.Column(db.String(20), nullable=False)  # 'create', 'update', 'delete'
    sync_version = db.Column(db.Integer, default=1)
    changed_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    synced_at = db.Column(db.DateTime, nullable=True)
    has_conflict = db.Column(db.Boolean, default=False)
    conflict_resolved = db.Column(db.Boolean, default=False)
    conflict_data = db.Column(db.Text, nullable=True)  # JSON of conflicting changes
    
    __table_args__ = (
        db.Index('ix_sync_meta_user_entity', 'user_id', 'entity_type', 'entity_id'),
        db.Index('ix_sync_meta_user_client', 'user_id', 'client_id'),
        db.Index('ix_sync_meta_changed', 'user_id', 'changed_at'),
    )
    
    def to_dict(self):
        return {
            'id': self.id,
            'entity_type': self.entity_type,
            'entity_id': self.entity_id,
            'local_id': self.local_id,
            'client_id': self.client_id,
            'action': self.action,
            'sync_version': self.sync_version,
            'changed_at': self.changed_at.isoformat() if self.changed_at else None,
            'synced_at': self.synced_at.isoformat() if self.synced_at else None,
            'has_conflict': self.has_conflict,
            'conflict_resolved': self.conflict_resolved,
            'conflict_data': self.conflict_data,
        }
