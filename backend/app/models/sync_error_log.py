"""Sync error log model - tracks errors during sync/import operations."""
from datetime import datetime, timezone
from app.database import db


class SyncErrorLog(db.Model):
    """Persists errors that occur during sync/import operations."""
    __tablename__ = 'sync_error_logs'

    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    operation = db.Column(db.String(50), nullable=False)  # 'push', 'pull', 'full_import', 'full_export', 'resolve_conflict'
    entity_type = db.Column(db.String(50), nullable=True)  # which entity type was involved
    client_id = db.Column(db.String(100), nullable=True)
    error_message = db.Column(db.Text, nullable=False)
    details = db.Column(db.Text, nullable=True)  # JSON with extra context (traceback, entity data, etc.)
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc), index=True)

    __table_args__ = (
        db.Index('ix_sync_error_user_created', 'user_id', 'created_at'),
    )

    def to_dict(self):
        return {
            'id': self.id,
            'operation': self.operation,
            'entity_type': self.entity_type,
            'client_id': self.client_id,
            'error_message': self.error_message,
            'details': self.details,
            'created_at': self.created_at.isoformat() if self.created_at else None,
        }
