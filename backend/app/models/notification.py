"""Notification model."""
from datetime import datetime, timezone
from app.database import db


class Notification(db.Model):
    __tablename__ = 'notifications'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    
    title = db.Column(db.String(255), nullable=True)
    message = db.Column(db.Text, nullable=True)
    notification_type = db.Column(db.Integer, nullable=True)
    link_id = db.Column(db.Integer, nullable=True)  # Reference only, no FK since cross-user refs
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    read_at = db.Column(db.DateTime, nullable=True)
    status = db.Column(db.String(100), nullable=True)
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    last_synced_at = db.Column(db.DateTime, nullable=True)
    
    def to_dict(self):
        return {
            'id': self.id,
            'title': self.title,
            'message': self.message,
            'notification_type': self.notification_type,
            'link_id': self.link_id,
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'read_at': self.read_at.isoformat() if self.read_at else None,
            'status': self.status,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
