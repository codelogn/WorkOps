"""Settings models."""
from datetime import datetime, timezone
from app.database import db


class AppSettings(db.Model):
    """Global settings per user (key-value pairs)."""
    __tablename__ = 'app_settings'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    
    key = db.Column(db.String(255), nullable=False)
    value = db.Column(db.Text, nullable=True)
    description = db.Column(db.String(500), nullable=True)
    updated_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc),
                           onupdate=lambda: datetime.now(timezone.utc))
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    last_synced_at = db.Column(db.DateTime, nullable=True)
    
    __table_args__ = (
        db.UniqueConstraint('user_id', 'key', name='uq_app_settings_user_key'),
    )
    
    def to_dict(self):
        return {
            'id': self.id,
            'key': self.key,
            'value': self.value,
            'description': self.description,
            'updated_at': self.updated_at.isoformat() if self.updated_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }


class AppSetting(db.Model):
    """App-specific settings (per app, per user)."""
    __tablename__ = 'app_specific_settings'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    app_id = db.Column(db.Integer, db.ForeignKey('apps.id', ondelete='CASCADE'), nullable=False)
    
    key = db.Column(db.String(255), nullable=False)
    value = db.Column(db.Text, nullable=True)
    updated_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc),
                           onupdate=lambda: datetime.now(timezone.utc))
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    last_synced_at = db.Column(db.DateTime, nullable=True)
    
    __table_args__ = (
        db.UniqueConstraint('user_id', 'app_id', 'key', name='uq_app_setting_user_app_key'),
    )
    
    def to_dict(self):
        return {
            'id': self.id,
            'app_id': self.app_id,
            'key': self.key,
            'value': self.value,
            'updated_at': self.updated_at.isoformat() if self.updated_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
