"""Sync lock model - prevents concurrent sync from multiple clients."""
from datetime import datetime, timezone, timedelta
from app.database import db


def _ensure_utc(dt):
    """Ensure a datetime is timezone-aware (UTC). MySQL returns naive datetimes."""
    if dt is None:
        return None
    if dt.tzinfo is None:
        return dt.replace(tzinfo=timezone.utc)
    return dt


class SyncLock(db.Model):
    """Server-side sync lock to prevent two clients from pushing simultaneously."""
    __tablename__ = 'sync_locks'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    client_id = db.Column(db.String(100), nullable=False)
    entity_type = db.Column(db.String(50), nullable=True)  # null = global lock, specific = per-entity lock
    
    acquired_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    expires_at = db.Column(db.DateTime, nullable=False)
    heartbeat_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    
    __table_args__ = (
        db.Index('ix_sync_lock_user_entity', 'user_id', 'entity_type'),
        db.Index('ix_sync_lock_expires', 'expires_at'),
    )
    
    DEFAULT_TTL_SECONDS = 60
    
    @property
    def is_expired(self):
        return datetime.now(timezone.utc) > _ensure_utc(self.expires_at)
    
    def refresh(self, ttl_seconds=None):
        """Extend the lock expiry (heartbeat)."""
        ttl = ttl_seconds or self.DEFAULT_TTL_SECONDS
        now = datetime.now(timezone.utc)
        self.heartbeat_at = now
        self.expires_at = now + timedelta(seconds=ttl)
    
    def to_dict(self):
        return {
            'id': self.id,
            'client_id': self.client_id,
            'entity_type': self.entity_type,
            'acquired_at': self.acquired_at.isoformat() if self.acquired_at else None,
            'expires_at': self.expires_at.isoformat() if self.expires_at else None,
            'heartbeat_at': self.heartbeat_at.isoformat() if self.heartbeat_at else None,
            'is_expired': self.is_expired,
        }
