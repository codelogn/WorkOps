"""AppTrigger model."""
from datetime import datetime, timezone
from app.database import db


class AppTrigger(db.Model):
    __tablename__ = 'app_triggers'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    app_id = db.Column(db.Integer, db.ForeignKey('apps.id', ondelete='CASCADE'), nullable=False)
    
    trigger_type = db.Column(db.String(100), nullable=False)
    trigger_config = db.Column(db.Text, nullable=True)
    cron_expression = db.Column(db.String(100), nullable=True)
    hotkey_combo = db.Column(db.String(100), nullable=True)
    is_enabled = db.Column(db.Boolean, default=True)
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    
    def to_dict(self):
        return {
            'id': self.id,
            'app_id': self.app_id,
            'trigger_type': self.trigger_type,
            'trigger_config': self.trigger_config,
            'cron_expression': self.cron_expression,
            'hotkey_combo': self.hotkey_combo,
            'is_enabled': self.is_enabled,
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
